import json
import os
import time
import uuid
from concurrent.futures import ThreadPoolExecutor
from urllib.error import HTTPError
from urllib.request import Request, urlopen

base = "http://127.0.0.1:" + os.getenv("MARKET_PORT", "8084")
user = str(uuid.uuid4())


def call(method, path, status, data=None, owner=user):
    url = base + path
    if owner is not None:
        url += "?user_id=" + owner
    body = None if data is None else json.dumps(data).encode()
    request = Request(url, data=body, method=method, headers={"Content-Type": "application/json"})
    try:
        response = urlopen(request, timeout=15)
    except HTTPError as error:
        response = error
    with response:
        payload = response.read()
        assert response.code == status, (method, url, status, response.code, payload)
        return json.loads(payload)


def create(amount, owner=user):
    order = call("POST", "/orders", 202, {"description": "Книга", "amount": amount}, owner)
    assert order["status"] == "NEW"
    return order["id"]


def wait_order(order_id, owner=user):
    deadline = time.monotonic() + 40
    while time.monotonic() < deadline:
        order = call("GET", "/orders/" + order_id, 200, owner=owner)
        if order["status"] != "NEW":
            return order
        time.sleep(0.2)
    raise AssertionError("Заказ не обработан: " + order_id)


def top_up(amount):
    return call("POST", "/accounts/top-up", 200, {"amount": amount})


def main():
    call("GET", "/orders", 400, owner=None)
    call("GET", "/accounts/balance", 404)
    call("POST", "/accounts", 201)
    call("POST", "/accounts", 409)
    call("POST", "/accounts/top-up", 400, {"amount": -1})
    call("POST", "/orders", 400, {"description": "Книга", "amount": 0.001})
    call("POST", "/orders", 400, {"amount": 10})
    call("POST", "/orders", 400, {"amount": 10, "description": "   "})
    call("POST", "/orders", 400, {"amount": 10, "description": "а" * 501})
    assert top_up(100.50)["balance"] == 100.50
    paid = create(40.50)
    assert wait_order(paid)["status"] == "FINISHED"
    assert call("GET", "/accounts/balance", 200)["balance"] == 60
    assert wait_order(create(61))["reason"] == "INSUFFICIENT_FUNDS"
    other = str(uuid.uuid4())
    call("GET", "/orders/" + paid, 404, owner=other)
    assert wait_order(create(10, other), other)["reason"] == "ACCOUNT_NOT_FOUND"
    print("Оплата, две причины отказа, валидация и разделение пользователей проверены.")

    with ThreadPoolExecutor(max_workers=8) as pool:
        list(pool.map(top_up, [2] * 20))
        ids = list(pool.map(create, [30] * 10))
    statuses = [wait_order(order_id)["status"] for order_id in ids]
    assert statuses.count("FINISHED") == 3 and statuses.count("CANCELLED") == 7
    assert call("GET", "/accounts/balance", 200)["balance"] == 10
    assert len(call("GET", "/orders", 200)) == 12
    print("20 пополнений, 10 заказов, 3 успешные оплаты, остаток 10 рублей.")


if __name__ == "__main__":
    main()
