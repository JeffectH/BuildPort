<div align="center">

<img src="public/images/logo.png" width="96" alt="Логотип BuildPort">

# BuildPort

**Один манифест, одна команда, все сторы.**

BuildPort публикует билд игры в Steam, VK Play, «Игры Ростелеком», Яндекс.Диск, Google Drive и на свой
сервер из одного манифеста: версия задаётся в одном месте, а секреты не записываются на диск открытым текстом.

[![CI](https://img.shields.io/github/actions/workflow/status/JeffectH/BuildPort/ci.yml?style=flat-square&label=CI)](https://github.com/JeffectH/BuildPort/actions/workflows/ci.yml)
[![Последний релиз](https://img.shields.io/github/v/release/JeffectH/BuildPort-releases?style=flat-square&color=ff5a1f&label=релиз)](https://github.com/JeffectH/BuildPort-releases/releases/latest)
[![Загрузки](https://img.shields.io/github/downloads/JeffectH/BuildPort-releases/total?style=flat-square&color=ff5a1f&label=загрузки)](https://github.com/JeffectH/BuildPort-releases/releases)
![Платформы](https://img.shields.io/badge/платформы-Windows%20%7C%20Linux%20CLI-333?style=flat-square)
![Лицензия](https://img.shields.io/badge/лицензия-MIT-333?style=flat-square)

[**Скачать**](#скачать-сборку) · [Возможности](#что-умеет) · [Сборка](#сборка-из-исходников) · [Тесты](#тесты) · [Участие](#участие) · [English](README.md)

<img src="public/images/steam-ru.png" width="760" alt="Приложение BuildPort, вкладка Steam">

</div>

> Статус: ранняя разработка. Все цели реализованы. Цели Steam, VK Play и «Игры Ростелеком» ещё не проверялись публикацией в живые сторы.

## Что это

BuildPort — инструмент на .NET для публикации билда игры. Одно и то же ядро обслуживает командную строку и приложение для Windows: то, что можно нажать в окне, можно запустить в CI.

Готовые исполняемые файлы публикуются в **[JeffectH/BuildPort-releases](https://github.com/JeffectH/BuildPort-releases)**. Этот репозиторий — исходный код.

## Зачем

Обычно у команды свой загрузчик на каждый стор. У каждого своё окно, своя копия номера версии и своё место, куда вставить токен. Версия разъезжается, токены оказываются в открытом виде рядом с билдом, а половина пайплайна остаётся ручной.

BuildPort заменяет это так:

- **Одна версия.** Она живёт в манифесте и попадает в описание билда каждого стора, в имя каждого архива и в каждый путь на сервере.
- **Секреты не лежат в репозитории.** В манифесте ссылки (`keystore:…`, `env:…`), а не значения. Значения — в хранилище ОС или в переменных окружения для CI.
- **Ничего не скрывается.** Каждая цель проверяется до загрузки, вывод инструментов сторов пишется в лог с вырезанными секретами, а частичный релиз так и называется.

## Что умеет

- **Steam, VK Play и «Игры Ростелеком»** в приложении и в CLI. SFTP, Яндекс.Диск, Google Drive и произвольная команда (`exec`) — в CLI.
- **Одна версия везде.** Задаётся один раз в манифесте.
- **Сначала проверка, потом загрузка.** Отсутствующий токен падает на preflight.
- **Честный частичный релиз.** Если одна цель из нескольких упала, остальные всё равно выполняются. Отчёт показывает, что ушло. `--retry-failed` перезапускает только упавшее.
- **Инструменты сторов не вшиты.** steamcmd, bstool и buildtool скачиваются у издателей или указываются вами. См. [docs/vendor-tools.md](docs/vendor-tools.md).
- **Steam Guard.** Приложение спрашивает код, когда он нужен steamcmd.
- **Интерфейс на русском и английском.**

## Платформы и сторы

| Цель | Приложение | CLI | Примечание |
|---|:---:|:---:|---|
| Steam | ✓ | ✓ | steamcmd. Steam Guard в приложении. |
| VK Play | ✓ | ✓ | bstool. Только Windows. |
| «Игры Ростелеком» | ✓ | ✓ | buildtool. Только Windows. |
| SFTP | | ✓ | атомарная замена файла |
| Яндекс.Диск | | ✓ | по желанию — публичная ссылка |
| Google Drive | | ✓ | путь загрузки не покрыт тестами |
| Любая команда | | ✓ | цель `exec` |

Готовые сборки:

| | Платформа | Откуда берётся |
|---|---|---|
| Приложение | Windows x64 | Release workflow, `BuildPort-win-x64.zip` |
| CLI | Windows x64 | Release workflow, `buildport-cli-win-x64.zip` |
| CLI | Linux x64 | Release workflow, `buildport-cli-linux-x64.tar.gz` |

Само решение собирается и на Windows, и на Linux — так устроен CI. Workflow релиза не делает архив для macOS. Установщики steamcmd для Linux и macOS — это `.tar.gz`, BuildPort их не распаковывает.

## Скриншоты

<table>
  <tr>
    <td><img src="public/images/vk.png" alt="Вкладка VK Play"></td>
    <td><img src="public/images/rt.png" alt="Вкладка RTGames"></td>
  </tr>
  <tr>
    <td><img src="public/images/tools.png" alt="Вкладка инструментов"></td>
    <td><img src="public/images/steam.png" alt="Английский интерфейс"></td>
  </tr>
</table>

## Скачать сборку

Каждая готовая сборка — один самодостаточный исполняемый файл: без установщика и без отдельной установки .NET.
Контрольные суммы — в `SHA256SUMS.txt` на странице каждого [релиза](https://github.com/JeffectH/BuildPort-releases/releases).

| | Платформа | Файл |
|---|---|---|
| **Приложение** | Windows 10/11 x64 | [BuildPort-win-x64.zip](https://github.com/JeffectH/BuildPort-releases/releases/latest/download/BuildPort-win-x64.zip) |
| **CLI** | Windows x64 | [buildport-cli-win-x64.zip](https://github.com/JeffectH/BuildPort-releases/releases/latest/download/buildport-cli-win-x64.zip) |
| **CLI** | Linux x64 | [buildport-cli-linux-x64.tar.gz](https://github.com/JeffectH/BuildPort-releases/releases/latest/download/buildport-cli-linux-x64.tar.gz) |

Файлы не подписаны сертификатом. При первом запуске Windows SmartScreen может показать предупреждение. Сверьте файл с `SHA256SUMS.txt`, если нужно проверить целостность.

Страницы, скриншоты и шаблоны issues для этих загрузок лежат в [public/](public/) и копируются в BuildPort-releases при теге версии. Как это устроено: [docs/releasing.md](docs/releasing.md).

## Сборка из исходников

Нужно:

- [.NET SDK 8.0](https://dotnet.microsoft.com/download/dotnet/8.0)
- Git
- Windows, если нужно запустить приложение и инструменты сторов, которые есть только для Windows

```bash
git clone https://github.com/JeffectH/BuildPort.git
cd BuildPort
dotnet build BuildPort.sln --configuration Release
```

Номер версии — это `<Version>` в [Directory.Build.props](Directory.Build.props). Его читают и CLI, и приложение. Правила смены: [docs/versioning.md](docs/versioning.md).

## CLI

У опубликованной сборки команда называется `buildport`. Из каталога с исходниками:

```bash
dotnet run --project src/BuildPort.Cli -- publish --manifest release.yaml --dry-run
dotnet run --project src/BuildPort.Cli -- validate
dotnet run --project src/BuildPort.Cli -- doctor
dotnet run --project src/BuildPort.Cli -- tools install
```

Те же команды у установленного бинарника:

```bash
buildport login steam             # один раз сохранить учётные данные в хранилище ОС
buildport publish --dry-run       # показать план и команды, ничего не меняя
buildport publish                 # проверить все цели, затем загрузить
buildport publish --retry-failed  # перезапустить только упавшее
buildport doctor                  # нет инструментов, не находятся секреты, токены лежат открытым текстом
buildport secret list             # какие ключи упоминает манифест; значения не печатает
```

`login steam` использует имя цели. Если `name` не задан, имя совпадает с `type`.

Коды выхода: `0` успех, `1` ошибка вызова или конфигурации, `2` частичный релиз, `3` preflight не прошёл и ничего не загружалось.

## Приложение

```bash
dotnet run --project src/BuildPort.Gui
```

Одно окно: общая версия, название игры и описание билда сверху, вкладка на каждый стор.

- **Steam, VK, RT** — папка билда, учётные данные, ветка. **Проверить** проверяет, **Загрузить** публикует, **Всё сразу** отправляет во все включённые сторы. Перед публикацией спрашивается подтверждение: билд, который дошёл до стора, обратно не забрать.
- **Инструменты** — ставят steamcmd, bstool и buildtool или указывают на уже лежащие копии. На Windows все три скачиваются как zip. steamcmd на Linux и macOS, а также bstool и buildtool вне Windows, требуют путь.
- **Настройки** — русский или английский, переключается сразу.

Код Steam Guard спрашивается в диалоге, когда он нужен steamcmd.

## Манифест

Манифест — YAML. Его предполагается коммитить. Поля с учётными данными — это указатели, не значения. Голый секрет отклоняется при загрузке файла.

```yaml
version: "1.4.0"
game: "My Game"
description: "Update build to v{version}"

artifacts:
  steam-win:  { path: "Builds/Windows", type: directory }
  public-zip: { from: steam-win, type: zip, file_name_template: "{game}_{version}.zip" }

targets:
  - type: steam
    artifact: steam-win
    app_id: "480"
    depot_id: "481"
    branch: default
    credentials:
      username: "keystore:buildport/steam/username"
      password: "keystore:buildport/steam/password"

  - type: sftp
    artifact: public-zip
    host: "builds.example.com"
    username: "deploy"
    remote_dir: "/var/www/downloads"
    private_key: "keystore:buildport/server/ssh-key"
```

Более полный пример — проверки, VK Play, Яндекс.Диск и закреплённый хеш файла — в [examples/release.yaml](examples/release.yaml). Как разрешаются указатели: [docs/secrets.md](docs/secrets.md).

## Тесты

```bash
dotnet test BuildPort.sln --configuration Release
```

Тестовый проект один: `tests/BuildPort.Core.Tests`. Он покрывает ядро, CLI и модели представления приложения. CI запускает эту команду на `windows-latest` и `ubuntu-latest`.

## Известные ограничения

Подробности — в [docs/roadmap.md](docs/roadmap.md). То, что меняет использование:

- **Steam, VK Play и «Игры Ростелеком» ещё не публиковались в живой стор через BuildPort.** Они реализованы и тестируются на сохранённом выводе инструментов.
- **`bstool.exe` от VK Play принимает токен аргументом командной строки.** Его видно в списке процессов, и bstool пишет команду в свой лог. BuildPort это не исправляет. `buildport doctor` сообщает о токенах, которые нашёл на диске открытым текстом.
- **steamcmd ставится автоматически только из zip на Windows.** Архивы для Linux и macOS — `.tar.gz`. Их ставят вручную и задают `steamcmd_path`.
- **bstool и buildtool ставятся автоматически только на Windows.**
- **`--dry-run` всё равно пакует zip-артефакты**, потому что проверке нужен готовый файл.
- **Путь загрузки Google Drive не покрыт тестами.**
- **Проверки раскладки Unity включаются, когда в корне билда есть `.exe`.** У Linux-билда Unity исполняемый файл без расширения, поэтому эти проверки пропускаются, и отчёт об этом говорит.
- **Отката нет.** Билд, который дошёл до стора, там и остаётся. Упавшая цель не отменяет те, что успели.

## Правила устройства

Это ограничения, а не предпочтения:

1. **В этом репозитории нет бинарников инструментов сторов.**
2. **Секреты не попадают в лог.** Каждое значение из хранилища регистрируется в редакторе, который фильтрует вывод, включая текст команд и вывод инструментов.
3. **Сначала preflight, потом загрузка.**
4. **Откат не обещается, потому что его нельзя сделать.**
5. **В GUI нет своей логики публикации.** Оно вызывает то же ядро, что и CLI.

## Участие

См. [CONTRIBUTING.md](CONTRIBUTING.md). Сообщения об уязвимостях: [SECURITY.md](SECURITY.md).

## Лицензия

Исходный код и бинарники начиная с **0.2.1** распространяются по [лицензии MIT](LICENSE).

Copyright (c) 2026 Evgeniy Mal'ko.

Бинарники 0.1.0 и 0.2.0 остаются под лицензией, которая лежала в тех архивах:
[public/licenses/BuildPort-License-through-0.2.0.md](public/licenses/BuildPort-License-through-0.2.0.md).

steamcmd, bstool и buildtool принадлежат своим издателям. Остальные библиотеки перечислены в
[public/THIRD-PARTY-NOTICES.md](public/THIRD-PARTY-NOTICES.md).
