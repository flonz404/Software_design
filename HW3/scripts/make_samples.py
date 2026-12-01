from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo

ROOT = Path(__file__).resolve().parents[1]


def write_entry(archive, name, content):
    entry = ZipInfo(name)
    entry.compress_type = ZIP_DEFLATED
    archive.writestr(entry, content)


def main():
    samples = ROOT / 'samples'
    samples.mkdir(exist_ok=True)
    with ZipFile(samples / 'valid.zip', 'w', ZIP_DEFLATED) as archive:
        write_entry(archive, 'Demo/Demo.csproj', '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>')
        write_entry(archive, 'Demo/Calculator.cs', 'namespace Demo;\npublic static class Calculator { public static int Add(int a, int b) { return a + b; } }\n')
    with ZipFile(samples / 'readme-only.zip', 'w', ZIP_DEFLATED) as archive:
        write_entry(archive, 'README.md', 'Здесь нет проекта и исходников.')
    with ZipFile(samples / 'invalid-project.zip', 'w', ZIP_DEFLATED) as archive:
        write_entry(archive, 'Demo.csproj', '<Project>broken XML')
        write_entry(archive, 'Program.cs', 'Console.WriteLine("Hello");')
    print('Созданы samples/valid.zip, readme-only.zip, invalid-project.zip')


if __name__ == '__main__':
    main()
