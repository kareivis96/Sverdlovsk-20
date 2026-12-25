# Свердловск-20

Шутер от первого лица с выносом добычи: бар, рейды, торговцы, верстак, обвесы на оружие. Можно играть одному или на общем сервере, до шести человек в рейде.

## Что нужно

- Windows 10 или 11, 64 бита
- Unity 6000.6.11f1. Пакеты редактор скачает сам при первом открытии
- Для сервера отдельно ставить ничего не надо: .NET 8 берётся из Unity

## Сборка клиента

В редакторе: меню «Свердловск-20» → «Собрать .exe». Без редактора, из корня проекта:

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.6.11f1\Editor\Unity.exe" -batchmode -quit -projectPath . -executeMethod S20.EditorTools.Setup.Build -logFile Logs\build.log | Out-Null
```

Игра появится в `Build\Sverdlovsk-20`. Другую папку задаёт ключ `-to`, например `-to Build\Test`. Перед сборкой в ту же папку закройте игру.

Сборка заново записывает `Look.asset`, `Main.unity` и `Pipeline.asset`, и git может показать в них изменения. Если вы их не правили, верните как было:

```powershell
git checkout -- Assets/Resources/Look.asset Assets/Resources/Look.asset.meta Assets/Scenes/Main.unity Assets/Settings/Pipeline.asset
```

## Сборка сервера

```powershell
powershell -ExecutionPolicy Bypass -File Tools\build-server.ps1
```

Сервер появится в `Build\Server`. Запуск на Windows, Linux и в Docker, порты и настройки описаны в [Server/README.md](Server/README.md).

Клиент и сервер собирайте из одного коммита: при разных версиях сервер не пустит игрока.

## Где что лежит

| Папка | Что внутри |
|---|---|
| `Assets/Scripts/Sim` | правила игры и сеть, общие для клиента и сервера |
| `Assets/Scripts/Client` | картинка, звук, управление, окна |
| `Assets/Resources` | данные, модели, звуки, шейдеры |
| `Assets/Tests` | тесты правил |
| `Server` | сервер на .NET и его проверка |
| `Tools` | скрипты, которыми собраны данные, модели, шейдеры и звуки |

Тесты запускаются в редакторе: Window → General → Test Runner → EditMode.
