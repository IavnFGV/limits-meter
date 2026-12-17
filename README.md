# Limits Meter

Минимальный PoC Rainmeter-скина для Windows 11: показывает остатки лимитов Codex и Claude и баланс OpenRouter на рабочем столе.

Данные берутся из `codexbar-cli.exe usage --json` (Win-CodexBar). Сами настройки и авторизация провайдеров остаются в Win-CodexBar.

## Состав

```text
LimitsMeter/
  LimitsMeter.ini              скин Rainmeter
  @Resources/
    LimitsMeter.ps1            запуск CLI и разбор JSON
tests/
  Test-Parser.ps1              автономные тесты парсера
  fixtures/                    примеры ответов CLI
README.md
```

## Требования

- Windows 10/11 с установленным Rainmeter (проверено на Rainmeter 5.0.0.5385).
- Windows PowerShell 5.1 (`powershell.exe`, входит в Windows).
- Win-CodexBar с `codexbar-cli.exe` той же версии/сборки.

## Установка

1. Установите и настройте Win-CodexBar, авторизуйте нужные провайдеры.
2. Включите в Win-CodexBar провайдеров **Codex**, **Claude** и **OpenRouter**. Команда `usage --json` без `-p` возвращает данные только включённых провайдеров.
3. Скопируйте папку `LimitsMeter` целиком в папку скинов Rainmeter:
   - обычная установка: `%APPDATA%\Rainmeter\Skins\LimitsMeter`
   - портативная установка: `<папка Rainmeter>\Skins\LimitsMeter`
4. Откройте `LimitsMeter\LimitsMeter.ini` и укажите полный путь к CLI в единственной настройке `CliPath`:

   ```ini
   [Variables]
   CliPath=C:\Tools\Win-CodexBar\codexbar-cli.exe
   ```

   Путь указывается без кавычек. Если путь неверный или файл отсутствует, скин покажет ошибку.
5. В Rainmeter нажмите «Обновить всё» или выберите скин `LimitsMeter` в списке скинов. Для ручной проверки CLI можно также выполнить:

   ```powershell
   powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File .\LimitsMeter\@Resources\LimitsMeter.ps1 -CliPath "C:\Tools\Win-CodexBar\codexbar-cli.exe"
   ```

## Что показывает скин

Скин обновляется сразу при загрузке/обновлении и затем каждые 5 минут. Вывод — четыре строки на однотонном фоне:

```text
Codex: primary 40% left; weekly 77% left
Claude: primary 72% left; weekly 55% left
OpenRouter: $15.00 left
Updated: 2026-12-17 14:53:49
```

- **Codex / Claude** — остаток в основном (`primary`) и недельном (`secondary`) окнах. Строка показывается только если доступны оба окна и ни одно из них не помечено как информационное.
- **OpenRouter** — оставшиеся кредиты из `cost.balance`. Для `USD` выводится со знаком `$`, для другой валюты — с кодом валюты.
- **`Unavailable`** — провайдер отсутствует в ответе, вернул ошибку (`error`) или для него нет полных данных. Остальные строки продолжают обновляться.
- **Ноль — это данные:** `primary 0% left` и `OpenRouter: $0.00 left` отличаются от `Unavailable`.
- **`Updated: ...`** — время последнего успешного получения ответа CLI.
- **`Error: ...`** — CLI не найден, путь к CLI пуст, CLI завершился с ошибкой, вернул не-массив/невалидный JSON или превысил таймаут (90 с). В этом случае все три строки показывают `Unavailable`, а внизу выводится причина; прошлое успешное значение не сохраняется.

Скрипт запускается из Rainmeter через `RunCommand` с `State=Hide`, поэтому окно консоли не появляется.

## Тесты

Из корня проекта:

```powershell
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File .\tests\Test-Parser.ps1
```

Ожидаемый результат: `Passed: 8; Failed: 0`.

Тесты покрывают:

- обычный ответ с Codex, Claude и OpenRouter;
- нулевые значения (`0%`, `$0.00`) — это не `Unavailable`;
- ошибку одного провайдера (Claude) — остальные строки сохраняют значения;
- отсутствие данных (информационное окно, отсутствующий `cost.balance`) — `Unavailable`;
- пустой список провайдеров;
- невалидный JSON;
- отсутствующий файл CLI;
- пустой `CliPath`.

Тест запускает только парсер на фикстурах и проверяет обработку ошибок; реальный аккаунт Win-CodexBar он не требует.

## Что проверено

- Windows PowerShell 5.1: `tests\Test-Parser.ps1` — 8 из 8 тестов пройдены.
- Схема JSON сверена с реальным `codexbar-cli.exe` v0.87.0 и исходниками Win-CodexBar.
- Windows 11, переносной Rainmeter 5.0.0.5385, скин загружен и отрисован (580×136). Через тестовый `codexbar-cli.exe`, подставляющий фикстуры вместо реального CLI, в окне Rainmeter проверены:
  - обычный ответ;
  - нулевой остаток (`0%`, `$0.00`);
  - ошибка одного провайдера (`Claude: Unavailable`);
  - отсутствие данных (`Unavailable`);
  - отсутствующий CLI (`Error: codexbar-cli.exe not found: ...` в нижней строке);
  - обновление по таймеру: с ускоренным `EndValue=5` скин повторно запускал CLI и обновлял `Updated:`; в поставляемом скине `EndValue=299` при `Update=1000` даёт те же 300 обновлений (5 минут) между запусками;
  - запуск PowerShell без видимого окна консоли.
- Реальный `codexbar-cli.exe` внутри Rainmeter с реальным аккаунтом не запускался: проверка в Rainmeter шла на тестовом CLI с фикстурами. Для боевого использования достаточно указать путь к настоящему CLI в `CliPath`.

## Ограничения PoC

- Нет истории, графиков, рейтингов, горячих клавиш и настроек интерфейса.
- Состав провайдеров фиксирован: Codex, Claude, OpenRouter.
- При полном сбое предыдущие успешные значения не сохраняются.
- Язык строк интерфейса и ошибок — английский/ASCII.
- Скин не упакован в `.rmskin`.
