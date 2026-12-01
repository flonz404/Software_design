import concurrent.futures
import json
import socket
import tempfile
import urllib.error
import urllib.request
import uuid

from local_services import ROOT, Services
from make_samples import main as make_samples


def free_ports():
    sockets = []
    try:
        ports = {}
        for service in ['Store', 'Analysis', 'Gateway']:
            server = socket.socket()
            server.bind(('127.0.0.1', 0))
            sockets.append(server)
            ports[service] = server.getsockname()[1]
        return ports
    finally:
        for server in sockets:
            server.close()


def request(base, path, method='GET', body=None, headers=None, expected=200, raw=False):
    req = urllib.request.Request(base + path, data=body, headers=headers or {}, method=method)
    try:
        response = urllib.request.urlopen(req, timeout=30)
    except urllib.error.HTTPError as error:
        response = error
    with response:
        data = response.read()
        assert response.status == expected, (method, path, response.status, data.decode(errors='replace'))
        if raw:
            return data
        return json.loads(data)


def upload(base, key, content, student='Иван Иванов', assignment='HW3', filename='work.zip', expected=200):
    boundary = 'VyshBuild' + uuid.uuid4().hex
    parts = []
    for name, value in [('student', student), ('assignment', assignment)]:
        parts.append(f'--{boundary}\r\nContent-Disposition: form-data; name="{name}"\r\n\r\n{value}\r\n'.encode())
    parts.append(f'--{boundary}\r\nContent-Disposition: form-data; name="file"; filename="{filename}"\r\nContent-Type: application/zip\r\n\r\n'.encode())
    parts.append(content)
    parts.append(f'\r\n--{boundary}--\r\n'.encode())
    return request(base, '/submissions', 'POST', b''.join(parts), {
        'Content-Type': 'multipart/form-data; boundary=' + boundary,
        'Idempotency-Key': key,
    }, expected)


def run(services):
    base = services.url('Gateway')
    for service in ['Store', 'Analysis', 'Gateway']:
        services.start(service)
    valid = (ROOT / 'samples' / 'valid.zip').read_bytes()
    invalid = (ROOT / 'samples' / 'readme-only.zip').read_bytes()
    key = str(uuid.uuid4())

    html = request(base, '/', raw=True)
    assert 'ВышBuild'.encode() in html
    assert b'renderReport' in request(base, '/app.js', raw=True)
    assert b'.Passed' in request(base, '/styles.css', raw=True)
    first = upload(base, key, valid)
    assert first['status'] == 'Passed' and first['report']['success'] is True
    assert first['id'] == key
    assert request(base, '/artifacts/' + key + '/content', raw=True) == valid
    assert request(base, '/artifacts/' + key)['size'] == len(valid)
    assert request(base, '/submissions/' + key + '/report') == first['report']
    print('PASS: загрузка, эвристика, отчёт, скачивание, страница', flush=True)

    assert upload(base, key, valid) == first
    conflict = upload(base, key, invalid, expected=409)
    assert conflict['code'] == 'submission_conflict' and conflict['submissionId'] == key
    assert request(base, '/assignments/HW3/reports')['total'] == 1
    concurrent_key = str(uuid.uuid4())
    with concurrent.futures.ThreadPoolExecutor(max_workers=2) as executor:
        futures = [executor.submit(upload, base, concurrent_key, valid) for _ in range(2)]
        results = [future.result() for future in futures]
    assert results[0] == results[1]
    assert request(base, '/assignments/HW3/reports')['total'] == 2
    print('PASS: повтор запроса, конфликт данных, одновременные повторы', flush=True)

    failed = upload(base, str(uuid.uuid4()), invalid)
    assert failed['status'] == 'Failed' and failed['report']['success'] is False
    corrupt = upload(base, str(uuid.uuid4()), b'broken zip')
    assert corrupt['report']['checks'][0]['code'] == 'invalid_zip'
    assert upload(base, str(uuid.uuid4()), b'', expected=400)['code'] == 'empty_file'
    upload(base, str(uuid.uuid4()), valid, student=' ', expected=400)
    upload(base, 'not-a-guid', valid, expected=400)
    upload(base, str(uuid.uuid4()), valid, filename='file.txt', expected=400)
    upload(base, str(uuid.uuid4()), b'x' * (10 * 1024 * 1024 + 1), expected=413)
    request(base, '/submissions/' + str(uuid.uuid4()), expected=404)
    print('PASS: отрицательные отчёты и валидация входных данных', flush=True)

    services.stop('Store')
    pending_key = str(uuid.uuid4())
    error = upload(base, pending_key, valid, expected=503)
    assert error['submissionId'] == pending_key and error['code'] == 'upstream_unavailable'
    assert request(base, '/submissions/' + pending_key)['status'] == 'Pending'
    assert request(base, '/submissions/' + pending_key + '/report', expected=409)['code'] == 'report_pending'
    assert request(base, '/assignments/HW3/reports')['pending'] == 1
    services.start('Store')
    assert upload(base, pending_key, valid)['status'] == 'Passed'
    assert request(base, '/submissions/' + pending_key + '/analysis', 'POST', b'')['status'] == 'Passed'
    assert request(base, '/assignments/HW3/reports')['pending'] == 0
    print('PASS: отказ Store, видимая Pending-сдача, восстановление без дубля', flush=True)

    services.stop('Analysis')
    error = upload(base, str(uuid.uuid4()), valid, expected=503)
    assert error['code'] == 'upstream_unavailable'
    request(base, '/assignments/HW3/reports', expected=503)
    assert request(base, '/artifacts/' + key + '/content', raw=True) == valid
    services.start('Analysis')
    services.stop('Store')
    services.start('Store')
    assert request(base, '/submissions/' + key) == first
    assert request(base, '/artifacts/' + key + '/content', raw=True) == valid
    summary = request(base, '/assignments/HW3/reports')
    assert (summary['total'], summary['passed'], summary['failed'], summary['pending']) == (5, 3, 2, 0)
    print('PASS: отказ Analyze, независимость Store, данные после перезапуска', flush=True)


def main():
    make_samples()
    with tempfile.TemporaryDirectory(prefix='vyshbuild-smoke-') as directory:
        services = Services(directory, free_ports())
        try:
            run(services)
            print('Все интеграционные сценарии пройдены.', flush=True)
        except Exception:
            for log in services.data_directory.glob('*.log'):
                print('\n' + log.name + '\n' + log.read_text(errors='replace')[-6000:])
            raise
        finally:
            services.close()


if __name__ == '__main__':
    main()
