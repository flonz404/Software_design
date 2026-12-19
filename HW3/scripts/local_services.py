import os
import subprocess
import time
import urllib.error
import urllib.request
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


class Services:
    def __init__(self, data_directory, ports):
        self.data_directory = Path(data_directory)
        self.data_directory.mkdir(parents=True, exist_ok=True)
        self.ports = ports
        self.processes = {}
        self.logs = {}

    def url(self, service):
        return f'http://127.0.0.1:{self.ports[service]}'

    def start(self, service):
        project = ROOT / 'src' / f'VyshBuild.{service}'
        dll = project / 'bin' / 'Debug' / 'net10.0' / f'VyshBuild.{service}.dll'
        if not dll.is_file():
            raise RuntimeError('Сначала выполните dotnet build VyshBuild.sln')
        environment = os.environ.copy()
        environment.update({
            'ASPNETCORE_URLS': self.url(service),
            'DataDirectory': str(self.data_directory / service),
            'Services__Store': self.url('Store') + '/',
            'Services__Analysis': self.url('Analysis') + '/',
            'DOTNET_ENVIRONMENT': 'Production',
        })
        log = open(self.data_directory / f'{service}.log', 'ab')
        self.logs[service] = log
        self.processes[service] = subprocess.Popen(
            ['dotnet', str(dll)], cwd=project, env=environment,
            stdout=log, stderr=subprocess.STDOUT)
        deadline = time.monotonic() + 20
        while time.monotonic() < deadline:
            if self.processes[service].poll() is not None:
                raise RuntimeError(f'{service} завершился. Лог: {log.name}')
            try:
                with urllib.request.urlopen(self.url(service) + '/health', timeout=1) as response:
                    if response.status == 200:
                        return
            except (urllib.error.URLError, TimeoutError):
                time.sleep(0.1)
        raise RuntimeError(f'{service} не запустился. Лог: {log.name}')

    def stop(self, service):
        process = self.processes.pop(service, None)
        if process is not None:
            process.terminate()
            try:
                process.wait(timeout=10)
            except subprocess.TimeoutExpired:
                process.kill()
                process.wait()
        log = self.logs.pop(service, None)
        if log is not None:
            log.close()

    def close(self):
        for service in list(self.processes):
            self.stop(service)


def main():
    services = Services(ROOT / 'data' / 'local', {'Store': 5081, 'Analysis': 5082, 'Gateway': 5080})
    try:
        for service in ['Store', 'Analysis', 'Gateway']:
            services.start(service)
        print('ВышBuild: http://localhost:5080', flush=True)
        print('Ctrl+C - остановить сервисы. Данные сохраняются в HW3/data/local.', flush=True)
        while True:
            for name, process in services.processes.items():
                if process.poll() is not None:
                    raise RuntimeError(f'{name} остановился. Проверьте data/local/{name}.log')
            time.sleep(1)
    except KeyboardInterrupt:
        print('\nОстановка сервисов...')
    finally:
        services.close()


if __name__ == '__main__':
    main()
