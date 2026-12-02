# Xtray

Быстрый, легковесный десктопный лаунчер для **Windows 11** (аналог PowerToys Run / Raycast), написанный на **C# (.NET 8, WPF)** без сторонних NuGet-зависимостей и компилируемый в один автономный `.exe`.

## Основные возможности

- **Фоновый режим и трей:** приложение запускается свернутым в системный трей с меню (`Открыть`, `Переиндексировать приложения`, `Выход`).
- **Мгновенный вызов (`Alt + Space`):** глобальная горячая клавиша через Win32 `RegisterHotKey` (с автоповтором регистрации и резервным `WH_KEYBOARD_LL`-хуком при старте), появление поверх всех окон (`Topmost`) в верхней трети активного монитора с автоматическим захватом фокуса ввода.
- **Чистые иконки и управление списком:** извлечение иконок приложений без стрелок ярлыков, фильтрация системных утилит и деинсталляторов из меню «Пуск», а также кнопка скрытия/возврата приложения при наведении на строку.
- **Умный поиск:**
  - Поиск по подстроке и границам слов.
  - Нечеткий поиск и аббревиатуры (например, `gch` находит `Google Chrome`).
  - Двусторонняя транслитерация раскладки ЙЦУКЕН ↔ QWERTY (например, `пщщпду` находит `Google`, `crhbyijn` находит `Скриншот`).
- **Ранжирование по частоте использования:** статистика запусков сохраняется в `usage_stats.json` рядом с `.exe`; при пустой строке поиска отображаются топ-7 самых частых приложений.
- **Системные действия:**
  - **Скриншот области экрана** (`ms-screenclip:`, также доступен по глобальному хоткею `Alt + S`)
  - **Перезагрузка ПК**
  - **Сон**
  - **Очистить корзину**
- **Конфигурация (`config.json`):** автоматическое создание при первом запуске, настройка горячих клавиш, дополнительных папок индексации и собственных команд.

---

## Быстрый старт для разработчиков

### Требования
- **Windows 10 / 11**
- **[.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)** (`winget install Microsoft.DotNet.SDK.8`)
- *(Опционально, только для сборки установщика)* **[Inno Setup 6](https://jrsoftware.org/isinfo.php)** (`winget install JRSoftware.InnoSetup`)

### Клонирование и запуск в dev-режиме

```powershell
git clone https://github.com/EgorDubovik/Xtray.git
cd Xtray
dotnet run
```

Для работы в **Visual Studio 2022**, **JetBrains Rider** или **VS Code** откройте решение `Xtray.sln`.

---

## Сборка в один автономный `.exe`

Требуется установленный **.NET 8 SDK** (на Windows).

### Автономный single-file `.exe` (без необходимости установки .NET у пользователя)

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o ./publish
```

Готовый файл появится по пути `publish/Xtray.exe`.

> **Примечание для ARM64:** замените `-r win-x64` на `-r win-arm64`.
> **Для запуска в режиме отладки:** `dotnet run`

### Сборка прод-версии с установщиком (`XtraySetup-1.0.0.exe`)

Для сборки автономного релиза и установщика (на базе **Inno Setup 6**, без требования прав администратора и с опцией автозапуска Windows) выполните:

```powershell
.\build-release.ps1
```

Скрипт создаст:
- `publish/Xtray.exe` — автономный портативный `.exe`;
- `dist/XtraySetup-1.0.0.exe` — полноценный Windows-установщик, которым можно делиться (установка в `%LocalAppData%\Programs\Xtray`, ярлык в меню «Пуск», опциональный автозапуск и деинсталлятор).

---

## Конфигурация (`config.json`)

Файл `config.json` создается автоматически рядом с `Xtray.exe` при первом запуске. Пример расширенного конфига:

```json
{
  "LauncherHotkey": "Alt+Space",
  "ScreenshotHotkey": "Alt+S",
  "CustomAppsFolder": "%USERPROFILE%\\PortableApps",
  "AdditionalFolders": [
    "D:\\Tools"
  ],
  "MaxResults": 7,
  "CustomCommands": [
    {
      "Name": "Windows Terminal",
      "Command": "wt.exe",
      "Arguments": "",
      "WorkingDirectory": "%USERPROFILE%",
      "Hotkey": "Alt+T",
      "RunAsAdmin": false,
      "Aliases": ["terminal", "wt", "терминал", "консоль"]
    }
  ]
}
```

### Поля `config.json`

| Поле | Описание | По умолчанию |
|---|---|---|
| `LauncherHotkey` | Глобальная комбинация открытия/скрытия лаунчера | `"Alt+Space"` |
| `ScreenshotHotkey` | Глобальная комбинация скриншота области экрана (`ms-screenclip:`) | `"Alt+S"` |
| `CustomAppsFolder` | Пользовательская папка со `.lnk` и `.exe` (поддерживает переменные окружения) | `""` |
| `AdditionalFolders` | Список дополнительных папок для индексации | `[]` |
| `MaxResults` | Количество отображаемых результатов (от `1` до `20`) | `7` |
| `CustomCommands` | Пользовательские команды с опциональной глобальной горячей клавишей | `[]` |

Поддерживаемые модификаторы горячих клавиш: `Alt`, `Ctrl` (`Control`), `Shift`, `Win`.

---

## Статистика запусков (`usage_stats.json`)

Хранится рядом с `Xtray.exe`:

```json
[
  {
    "Id": "c:\\programdata\\microsoft\\windows\\start menu\\programs\\google chrome.lnk",
    "LaunchCount": 14,
    "LastUsed": "2026-11-30T11:30:00"
  }
]
```

---

## Архитектура проекта

- `Native/` — Win32 P/Invoke (`NativeMethods.cs`) и COM-резолвер ярлыков `.lnk` (`ShellLinkResolver.cs`).
- `Models/` — модели данных (`AppEntry`, `AppEntryType`, `UsageStat`, `AppConfig`, `SearchResultItem`).
- `Services/` — `ConfigService`, `StatsService`, `IconService`, `AppIndexerService`, `SearchEngineService`, `HotkeyService`, `ExecutionService`, `TrayIconService`.
- `ViewModels/` — `ViewModelBase`, `RelayCommand`, `MainViewModel`.
- `Views/` — окно лаунчера (`LauncherWindow.xaml`, `LauncherWindow.xaml.cs`).
- `Converters/` — `BoolToVisibilityConverter`.
