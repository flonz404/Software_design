import subprocess
import time
from pathlib import Path
from urllib.error import URLError

from smoke_test import call, create, top_up, wait_order


def compose(*args):
    subprocess.run(["docker", "compose", *args], cwd=Path(__file__).resolve().parents[1], check=True)


def main():
    call("POST", "/accounts", 201)
    top_up(100)
    try:
        compose("stop", "rabbitmq")
        order_id = create(45)
        compose("restart", "orders")
        for _ in range(30):
            try:
                pending = call("GET", "/orders/" + order_id, 200)
                break
            except (URLError, AssertionError):
                time.sleep(0.5)
        else:
            raise AssertionError("Orders не запустился")
        assert pending["status"] == "NEW"
        assert call("GET", "/accounts/balance", 200)["balance"] == 100
        print("Заказ сохранён в NEW при недоступном брокере.")
    finally:
        compose("start", "rabbitmq")

    assert wait_order(order_id)["status"] == "FINISHED"
    assert call("GET", "/accounts/balance", 200)["balance"] == 55
    print("После восстановления RabbitMQ заказ оплачен. Остаток 55 рублей.")


if __name__ == "__main__":
    main()
