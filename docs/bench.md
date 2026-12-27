# Повторить сбой по отчёту

В отчёте есть журнал `events.jsonl`: по строке на событие. По нему запускают второй виджет рядом с рабочим, с теми же настройками и такими же ответами программ. Настоящие входы, история и настройки при этом не нужны и не читаются.

```
dotnet build src\LimitsMeter.Tests -c Release
scripts\bench.ps1 -Claude hang -Codex ok -DelayMs 3000
```

`codex`, `claude` и `agy` подменяет `src/FakeCli`. Папка стенда – `%TEMP%\limits-meter-bench`, другую задаёт `-Folder`, пустую заново – `-New`. Настройки лежат в `data\settings.json`, их правят, пока виджет стенда закрыт. Журнал стенда рядом: `data\events.jsonl`.

## Как читать журнал
1. Найдите сбой: `"status":"failed"`. Запомните его `run` – номер запуска. Остальные строки с тем же `run` – та же работа программы. `demo` – это был показ на выдуманных числах.
2. `start` говорит, как запустили (`mode`: usual, demo, updated, rescue) и кто (`by`: person, windows, update, program; `program` – окно после сбоя открыл сам виджет или его открыли с `--rescue`). Windows о себе не сообщает: `windows` значит, что автозапуск включён и вход в систему был меньше трёх минут назад.
3. Последняя строка `state` перед сбоем – что было выбрано. Перенесите в `settings.json` по таблице ниже.
4. `place` – где работало. `poll_*`, `account_*` – кто как отвечал и за сколько.
5. Нет `ready` – виджет не успел открыться. Нет `exit` – он упал, завис или его остановили. Есть `begin` без строки с тем же именем после неё – на этом всё и встало.

## Что выбрано: `state` → `settings.json`
| В журнале | В настройках |
| --- | --- |
| `view` simple | `"SimpleView": true` |
| `visible`, `paused`, `topmost`, `notifications`, `watch` | `WidgetVisible`, `Paused`, `Topmost`, `Notifications`, `Watch` |
| `view`: paper history (до 0.5.0 – `history` paper) | `"PaperHistory": true` |
| `peek_key` | `PeekKey`. Какая буква, журнал не говорит. На стенде лучше `""`: сочетание занято рабочим виджетом |
| `size` 150/100 | `"Size": 150, "PanelSize": 100` |
| `boiler_share` | `BoilerShare` |
| `codex` «pasta monitor, off» | `"CodexScene": "Pasta", "CodexEater": "monitor", "CodexShown": false`. Так же для `claude` и `antigravity` |
| `costume` | `Costume`, а calendar – не задан |
| `accounts` «codex 2, …» | Столько записей в `Accounts`, считая основной вход: `{"Service":"Codex","Id":"0000000a","Name":"b"}` |
| `account_on_card` added | У добавленного аккаунта `"OnCard": true` |
| `account_marks` | Сколько аккаунтов с `Quick`, с названием, с известной почтой и с `"Recharge": "Off"` |
| `claude_folders` | Сколько папок в `ClaudeFolders` |
| `file` | Read – настройки прочитаны, None – файла не было, Broken – испорчен (положите в файл `{`), Locked – был занят |

## Как отвечали программы → параметры стенда
| В журнале | Параметр |
| --- | --- |
| `poll_claude`, `result` Ok | `-Claude ok`. Старая версия, которая не знает `get_usage`, – `no-question`, не отвечает на него – `mute`, перечитывает чаты – `heavy` |
| SignIn, Error, Missing | `login`, `error`, `missing`. Вход есть, а лимитов нет – `-Claude no-limits` |
| Old | У Antigravity `old`, у неё же и у Claude `spends`: программа стала тратить лимит на вопрос. Виджет запоминает это файлом `data\*-not-supported.txt` и больше не спрашивает, пока программу не обновят |
| Вид ошибки Timeout | `hang`: ответа нет, виджет сдаётся через 40 секунд |
| `account_*` Unknown | `unknown-account` или `bad-account` |
| Board | Числа взяты у Очанки. Положите её `limits.json` со свежим `written_utc` в папку `board` стенда, она задана в `LIMITS_METER_BOARD` |
| `ms` | `-DelayMs`, для одной программы `-ClaudeDelayMs` |
| `account` added | Спрашивали добавленный аккаунт, а не основной |

Опрос идёт часто, поэтому строка появляется, только когда ответ стал другим или пришёл намного медленнее обычного. Нет новой строки – всё как в прошлой.

## Остальное
- `place`: сборка Windows, язык, экраны с масштабом, тема, высокая контрастность, анимация Windows, место на диске (low – меньше 1 ГБ) и как установлены программы: exe, cmd или missing. Версии – в строках `version_*`.
- `session`: сон, пробуждение, блокировка, другой набор экранов.
- `install_*`, `sign_in_*`, `prices_*`, `costs_scan`, `update_*`, `feedback_send`: чем закончилось и за сколько. На стенде `install_*` скачивает настоящий установщик, не нажимайте эту кнопку.
- `second_start` с NotResponding: виджет запустили ещё раз, а открытый не отозвался. `name_*` со Stranger: под названием аккаунта ответил другой аккаунт.
- Автозапуск один на пользователя: на стенде его не переключайте.
- `exit`: person – закрыл человек, update – ради обновления, installer – попросил установщик, windows – конец сеанса, already_running – виджет уже был открыт.

Почты, названий аккаунтов, путей, ключей, остатков и текста ответов в журнале нет.
