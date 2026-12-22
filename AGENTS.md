# FC-Remote: что нужно знать до правок

Файл читается агентом в начале сессии, поэтому здесь только то, чего не видно из кода.
Семейство репозиториев и комплектация архивов — в `../../AGENTS.md` (корень FC-Comander).

## Слои

- `src/core/Domain` — политики и DTO удалённого стола (мелкие файлы, один тип на файл).
  Слоёв `Application` / `Shared` нет.
- `src/infrastructure`: `Capture` (кадр экрана, ввод, буфер) и `CommanderExchange`
  (SignalR-клиент к `fc`).
- `src/presentation/RemoteApp` — продукт `fc-remote` (`Sdk.Worker`,
  `<AssemblyName>fc-remote</AssemblyName>`).

Контракт с `fc` (методы хаба, DTO в `Domain.RemoteDesktop`) меняется только вместе с `fc`.
Новые методы хаба «на всякий случай» не заводятся.

## Роли процесса

Один бинарь, две роли по аргументам и SessionId:

- `--service` без `--desktop` в Session 0 — сторож: поднимает копию на столе кассира;
- `--service --desktop` — рабочий процесс на столе (захват, ввод, обмен с хабом).

Без `--service` процесс сразу выходит (его поднимает host).

## Каталог логов

Логи пишутся в `%ProgramData%\Automation\fc-remote\log`. Это не каталог данных
агента `fc` (`%ProgramData%\Automation\fc`): путать имена нельзя.

## Сборка и тесты

```powershell
dotnet build FrontolConfigurator-Remote.sln -c Debug -m:1 /nodeReuse:false
dotnet test src/tests/Domain.Tests/Domain.Tests.csproj --no-restore
dotnet test src/tests/RemoteApp.Tests/RemoteApp.Tests.csproj --no-restore
```

`-m:1 /nodeReuse:false` — как у FC-Agent: в песочнице агента иначе MSBuild/VSTest
не стартуют.
