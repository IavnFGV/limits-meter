# Limits Meter

[Русский](README.md)

A widget for the Windows desktop. It shows how much is left of your Codex, Claude and Antigravity limits for 5 hours and for the week, and when they reset. Every service can have its own look: a pasta eater or a steam engine.

![On the left a steam engine and pasta together, on the right all services as pasta, below the simple view. The numbers are made up](docs/widget.png)

This is an unofficial hobby project, not connected with OpenAI, Anthropic or Google. The pasta is a parody of an early AI video, and all the eaters are made up.

The widget itself speaks only Russian. Its labels are given here as you see them, with a translation.

## Installation

Download `LimitsMeter-…-win-x64-setup.exe` from [Releases](https://github.com/IavnFGV/limits-meter/releases) and run it. No administrator rights are needed, .NET is included.

- On the first start the widget opens the page «Подключение» (Connection) by itself: it installs `claude`, `codex` or `agy` with the official installer and helps you sign in. One of them is enough. Later you find this page in the settings.
- An update is downloaded and installed with a button in the section «Обновление» (Update). There is no installer window: the widget closes, a steam engine in its place shows how many percent are installed, then the widget opens by itself. If the update fails, the previous version opens and offers to send a report.
- Your settings stay in `%LOCALAPPDATA%\LimitsMeter` when you update or uninstall.

## How to use it

Drag the widget with the mouse. Its place is remembered separately for every set of monitors. The menu of the right button, on the widget or on its icon near the clock, pins the **animated view** («вид с анимацией») or the **simple view** («простой вид»). For every service the simple view shows what is left for the week and for 5 hours, the time to each reset, a mark of even spending and a forecast. It has no animation.

- **Quick view** («Быстрый просмотр»): `Ctrl+Alt+L` or the item in the icon's menu shows a compact simple view near the clock for 5 seconds. It does not take the focus and does not change the pinned view. The shortcut can be changed or switched off in the settings.
- **Codex**, **Claude** and **Antigravity** in the same menu and in the settings open the choice for each service: whether to show it, steam engine or pasta, and who eats. Antigravity is off at first. A service that is off is neither shown nor asked, and its history does not grow. At least one always stays on.
- **History** («История замеров…») in the same menu opens a separate window. Choose the service, the limit, a recent period or the whole history, and the look, «Тёмная» (Dark) or «Бумага» (Paper). The data and the statistics are the same in both. At the bottom is the [cost of what you spent](#cost-at-api-prices).

- **Follow the limits** («Следить за остатками») is in the same menu and in the settings. Switched off, the widget starts nothing, uses no network for the limits and checks nothing by a timer; you see the last numbers and how old they are. A metered network does the same. **Ask now** («Спросить сейчас») always works.

In the animated view a click on the bottom line asks at once too.

On the first start after installation or an update the widget switches to the pasta once and tells you about it. To bring the steam engine back: right button on the widget → name of the service → **«Паровая машина»**. After that your choice stays. If the simple view is pinned or the widget is hidden, the switch waits until the animated view is on the screen at a start.

### The block under the card

Every card in the animated view has one, with 5 hours and the week apart:

- **You can go faster, even, or too fast** («можно быстрее», «ровно», «слишком быстро»). The widget compares how many percent are left of the limit and of the time to the reset. More limit than time means a reserve, you can go faster. Less means too fast. It also says "too fast" despite a reserve when the forecast says that the limit ends before the reset. While nothing is being spent, it says «потрачено лишнее» (overspent) instead. Point the mouse at it to see the percent.
- **Spending per minute**, for example `-1.3%/мин`, is the average of the last 15 minutes. Without work it says «расхода нет» (no spending).
- **Time to the reset** with a clock sign is here for the pasta. The steam engine has it on the card itself.

The size of the block is set apart from the size of the widget, from 75 to 200 %. If the whole widget does not fit on the screen, it makes itself smaller.

### Two groups of limits in Antigravity

Antigravity counts its own models (**Gemini**) and those of others (**Claude + GPT**) apart. Each group has its own week and its own 5 hours.

- **The pasta shows both at once.** The card is wider than the others: Gemini on the left, Claude + GPT on the right, one eater in the middle. He eats his own limits himself, hanging upside down. For the others he puts on a mask, turns over, sits like everybody else and eats with the other hand from the right bowl. There are two masks in turn: the eaters chosen for Claude and Codex.
- **The simple view and the quick view** have two lines for Antigravity, one for each group.
- **The steam engine** has two boilers and one wheel: Gemini on the left, Claude + GPT on the right. The fire burns under the group that is being spent, the rod of the other one is taken off. When both are spent, two pistons push the wheel and it turns faster. The steam is slightly blue on the left and slightly warm on the right. Point the mouse at a boiler to see the day of the weekly reset.
- The program does not tell which model works. The widget learns it from what is left, so it is one poll late.
- The notification about 10 % comes for both groups.
- In the history the groups are chosen in the list of accounts. Claude + GPT is recorded since the version that brought the groups.

### Several accounts

If you have more than one account of a service, add the others in the settings: **«Аккаунты»** (Accounts) → **«Добавить аккаунт»** (Add account) → **«Войти»** (Sign in). The program of the service does the sign-in itself, in a separate folder, so the main sign-in does not change. If the browser offers the old account at once, change it there or open the link from the black window in a private window.

- **The main Claude account** is the one signed in to `~/.claude`. A launcher that changes `CLAUDE_CONFIG_DIR` does not affect this row.
- **A name belongs to an e-mail address.** If another account answers under it, the widget does not show somebody else's limits but says «аккаунт сменился» (the account has changed). Confirm the change there with **«Всё верно»** (That is right).
- **The address** of every account, the main one too, is seen in this section. The widget warns you if you signed in to the same account twice.
- **The animated card** shows one account of a service. Choose it there or in the menu of the right button → name of the service. With several accounts the chosen name is added to the title.
- **The quick view** and the simple view show all marked accounts, each in its own line.
- **The notification about a recharge** is set for every account: if the limit was running out (10 % or less was left), every time, or never. For accounts that are not on the card «Не сообщать» (Do not tell) also switches off the warning about 10 %.
- An account is asked only while somebody works with this very account, and once after its limit has been reset.
- The widget only shows what is left. It does not change the account you work with in the programs.
- **«Убрать»** (Remove) takes the account out of the widget together with its sign-in on this computer. The history stays.

### Cost at API prices

![The history window: a chart of what is left, below it the cost for today, 7 and 30 days and all time. The numbers are made up](docs/history.png)

The history window shows what the same tokens would cost through the API: today, 7 days, 30 days and all time. **With a subscription this money is not charged.** It is a way to see how much the subscription gives you.

- **Spending** is taken from the logs of the programs on this computer. The account chosen at the top of the window changes the sums too; [how they are divided](#how-spending-is-divided-between-accounts) is below. Work on other computers and in the browser is not seen. The programs delete old logs in time, but the widget keeps what it has counted.
- **Prices update themselves:** once a day the widget reads the official pages of OpenAI, Anthropic and Google. A new price counts from the day the widget saw it, earlier spending stays at the earlier price. For 30 days a line under the sums reminds you of the change. Without a network the last known prices are used.
- **A model without a known price** is not in the sum. Under the sums you see which one it is and how many tokens it took.
- **What is left of Codex credits** is shown if you bought any.
- **Not counted** are web search, other paid tools and the fast mode of Codex. For Antigravity the sum is approximate: the format of its logs is not described anywhere.

#### How spending is divided between accounts

The service tells the limits of every account itself. Spending is counted from the logs, and they do not always name the account, so it has to be worked out:

| Program | How the widget learns the account |
| --- | --- |
| **Codex** | The number of the account is written at the beginning of every session. The widget finds the address for that number by who was signed in during these sessions. A session belongs as a whole to whoever started it. |
| **Claude** | By the folder of the sign-in. If every account has its own `projects` folder, everything in it is its own. If `projects` is shared (a link to one folder), the widget looks whose `history.jsonl` holds the session and when: a session continued under another account is divided by time. |
| **Antigravity** | It does not: the log does not name the account. The sums are common. |

If different accounts signed in to one folder in turn, spending is divided by the time of the sign-in. The widget notices the change when it asks for the limits, and judges the past by its own history.

**What the widget takes for the usual layout of folders:**

- the main Claude sign-in is `~/.claude`; the folder from `CLAUDE_CONFIG_DIR` only if there is no sign-in in `~/.claude` and it is not inside `~/.claude-accounts`; the main Codex sign-in is `~/.codex` or `CODEX_HOME`;
- other Claude accounts are subfolders of `~/.claude-accounts`, each with its own `.claude.json` and `history.jsonl`;
- accounts added in the widget itself.

**If yours is different, the sums by account will be wrong.** The total is still right for the folders the widget sees. What happens and what to do:

| What you see | Why | What to do |
| --- | --- | --- |
| No spending of a Claude account at all | Its folder is somewhere else | Close the widget and write the full path into `ClaudeFolders` in `%LOCALAPPDATA%\LimitsMeter\settings.json`: `"ClaudeFolders": ["D:\\claude\\work"]` |
| A lot under «Без аккаунта» (Without an account) | Work before the first start of the widget, sessions without a trace in `history.jsonl` (for example `claude -p` from scripts), or one `history.jsonl` for all accounts | Give every account its own `CLAUDE_CONFIG_DIR` folder. The old part cannot be found out any more |
| Spending is under the wrong account | The account in one folder was changed while the widget was closed | Keep the widget running when you change it, or sign in to different accounts in different folders |
| An account switcher replaces the sign-in files in one folder | The widget learns about the change only at the next poll, after up to 5 minutes of work | A small error remains, separate folders help |

If your way is not here, the search for folders is all in one place: `src/LimitsMeter.Core/Costs/SignIns.cs`. Change it there, or tell the developer how your folders are laid out through **«Написать разработчику…»** (Write to the developer).

#### How prices changed

![A chart of prices: lines of Codex models by day and a list of models with prices. The spending is made up, the prices are real](docs/prices.png)

The switch **«Лимиты / Цены»** (Limits / Prices) at the top of the history window shows how the price of a million tokens changed for every model: input, output, reading from the cache and writing to it, each apart.

- **The models you used are marked first**, up to five. Add the others with a tick in the list on the right, up to eight lines in all.
- **A dot** is the day from which a price counts. Point the mouse at the chart to see the prices of that day in the list, or at a model to highlight its line and read all its prices.
- **Past prices** come with the program from the beginning of June 2026 for Claude, from the end of July for Codex and from March for Gemini. They are taken from copies of the official pages in the web archive and from Google's changelog. Copies were not made every day, so a change may have happened before the marked day, sometimes by a few weeks.
- These are the prices of normal speed and normal length. Some models charge more for long requests: the cost of your spending counts that, the chart does not.

### Steam engine

- **The numbers** are what is left, as the service tells it. `--` means "no data", not zero.
- **The plates with a clock** tell how long it is to the reset: days and hours for the week (`3д 10ч`), with the day and time in smaller letters beside them; hours and minutes for the 5 hours.
- **The water in the tank** is what is left of the week. One mark on the right is one full boiler for 5 hours.
- **The water in the boiler** is what you can spend now: if the week is not enough for the rest of the 5 hours, there is less water than the number says. The widget works out the share of the boiler in the week from your history; before that it takes the estimate from the settings.
- **The dashed line in the vessels** is where the water would be with even spending. Water above it is a reserve; below it you have overspent, and the missing water is highlighted. Point the mouse at a vessel to read this in words.
- **The bottom line** is a forecast if a limit ends before its reset: `Лимит недели сработает ~пт 20:00` (the weekly limit is reached about Fri 20:00), `Лимит 5 ч сработает ~21:40`. The weekly one is counted by the average spending since the beginning of the week, the 5-hour one by the last minutes of work. If the limit is enough, there is no forecast.
- **Grey glass** means no data. If a poll fails, the last numbers stay for up to half an hour, get paler, and you see how old they are.
- **The wheel, the fire and the steam**: the engine runs while the program of the service works on this computer or while the rest goes down. The speed of the wheel shows the average spending of 15 minutes: the services tell only whole percent, so two polls in a row usually show no difference. At `0%` for the week or for 5 hours the fire goes out and the engine stands. The water splashes even when the engine rests.
- **The warning** is one Windows notification when 10% or less is left.
- **Polls** happen only while you work: Claude once in 5 minutes, Antigravity once in 15. After many questions in a day they become rarer, so that 10 MB of traffic are enough. What is left of Codex the widget takes from the log of Codex itself, and starts its program after the work, after a reset and after a new sign-in, at most once in 3 hours. Nobody works – nobody is asked, except once after a reset. The widget notices the beginning of work within half a minute by the time the session files changed.
- **What it costs** is in the settings, under «Следить за остатками»: processor, memory, disk and network for today, apart for the widget and for the programs it has started. A usual working day takes about 10 MB of traffic, [measurements](docs/cost.md) (in Russian).

### Pasta

- **The bowl of pasta** is what is left of the week, **the bottle of sauce** is what is left of 5 hours. The same in numbers is beside them. At 10 % and less the number turns red.
- **The line with arrows** is where the level would be with even spending. What is missing below it is hatched. Point the mouse at the bowl or the bottle to read this in words, for the week also with the day and time of the reset.
- **The numbers go down smoothly** between polls with the measured speed, but no further than 0.9 % from the last answer of the service. Zero appears only when the service itself has said so.
- **The eater** works together with the program: the more is spent, the faster he eats and the more mistakes the "video" has. Without work he sits and blinks, without sauce he waits for the reset, and when the week is over he takes off his mask and leaves.
- **Who eats**: 15 eaters to choose from, click the eater. The bowl of Antigravity hangs upside down.
- **Costumes** change with the calendar: New Year, Halloween, Pasta Day, Cosmonautics Day. You can choose any of them in the settings.

### If the widget does not start

After a failure the widget offers a window with two sections: install a new version and write to the developer. The same window is offered if you start the widget again while the running one hangs and does not answer for 15 seconds. `LimitsMeter.exe --rescue` opens it too. The message will hold the records of the failure: its kind and its place in the code, from the journal of the widget and from the Windows event log (only about the widget, for 14 days). They hold no error texts, names or paths, and you see everything before it is sent.

`LimitsMeter.exe --demo` shows the widget with made-up data, `--demo 3` begins with the third example.

## Where the data comes from

| Service | Request |
| --- | --- |
| Codex | During work the last record about the limits in its log `~/.codex/sessions`. Otherwise `codex app-server`, method `account/rateLimits/read` |
| Claude | `claude -p`, the control request `get_usage`, which does not ask the model. The telemetry of `claude` is off for this question: it takes more than nine tenths of the traffic. If a version does not know the question, the command `/usage`, at most once in 30 minutes: it reads all chats of the last week again |
| Antigravity | `agy usage`, limits of Gemini and of Claude + GPT apart, does not ask the model |

**The numbers may come from [Busy Eyebright](https://github.com/IavnFGV/busy-eyebright).** It is a board of AI agents that asks the same programs. While it is open, the widget takes what is left from its file `%LOCALAPPDATA%\busy-eyebright\limits.json` and does not start the programs itself. Only once after its own start and after a new sign-in it asks Codex and Claude itself, to learn whose account it is. While it is open, it decides when to ask again: when nobody works a number may be hours old and still be true. When Busy Eyebright is closed, the widget asks by itself again after three minutes, by the same rules: an old number alone is no reason to ask. The e-mail in the file is only compared with the one the widget knows.

The whole available history is kept in `%LOCALAPPDATA%\LimitsMeter\history.csv`. It is not sent anywhere and is not part of a message to the developer. Old versions deleted records older than 30 days; those do not come back by themselves. Polls without changes are not recorded, so a gap between dots does not tell whether nothing was spent or the widget was closed.

After every successful poll the widget writes what is left to `%LOCALAPPDATA%\LimitsMeter\limits.json`. This is for other programs on this computer: [Busy Eyebright](https://github.com/IavnFGV/busy-eyebright), a board of AI agents, shows the limits of all services from it. The file holds only what you see in the widget: the service, the name you gave the account, what is left, the time of the reset and of the poll. There are no e-mail addresses in it. The file is not sent anywhere and is not part of a message to the developer. After its start the widget shows the numbers from it until it learns new ones.

**Which account of Claude is at work** the widget learns from the folder where the logs change. If the folder `projects` is shared, it looks into the `history.jsonl` of every sign-in and takes the number of the session and the time. Without a trace it takes the main account.

After an update open **«История замеров… → Привязать старые замеры…»** (History → Assign old records). The widget shows which accounts you are signed in to now and how many old records every service has. Confirm only if those records really belong to these accounts. If the account of a service is not known, its old records stay as they are. A copy `history.csv.bak-*` is made next to the history first. New records are written with the account if the program of the service has told it; new records whose account is unknown for the moment take no part in this. When records of different accounts are shown together, they are dots without a common forecast.

For the cost the widget reads logs once a day, and every 5 minutes while the history window is open: `~/.codex/sessions`, `~/.claude/projects`, `~/.gemini/antigravity-cli/conversations` and the same folders of added accounts. The logs hold your conversations too, but the widget takes only the time, the name of the model, the numbers of the session and the account, and the token counters. To divide spending between accounts it also takes the address from `.claude.json`, and the time and the session number from `history.jsonl`, without the text. The counters, the addresses and the times of the sign-ins are kept in `%LOCALAPPDATA%\LimitsMeter\spending.csv`, new prices beside it in `prices.json`. None of this is sent anywhere: the widget opens the pages with prices like any reader.

The programs keep the sign-ins themselves, the widget does not read the tokens. Added accounts are signed in in folders under `%LOCALAPPDATA%\LimitsMeter\accounts`. The sign-in files are there, do not give them to anybody. If some version of `claude` or `agy` takes the request for an ordinary question, the widget notices it from the first answer and does not ask that version again, so as not to spend your limit.

## Development

You need the .NET SDK 8.

```powershell
dotnet test src/LimitsMeter.Tests
dotnet run --project src/LimitsMeter.App -- --demo
.\package.ps1 -Fast
```

How the code is laid out, how updates, prices, messages and the journal work, how to repeat a failure from a report, what the widget costs the computer and how to release: in the [Russian README](README.md).
