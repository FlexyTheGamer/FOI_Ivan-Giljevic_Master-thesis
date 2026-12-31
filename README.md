# FOI_Ivan-Giljevic_Master-thesis
Web Application for Training Complex Tactical Utility Throwing Procedures in Counter-Strike 2

UtilityLab shows grenade lineups on a map, places you on the throw position on your own CS2 server and measures where your grenade lands.

## Structure

| Folder | Content |
|---|---|
| `code/backend` | ASP.NET Core API, SignalR hubs, PostgreSQL database |
| `code/frontend` | React web app |
| `code/agent` | Local program that starts the CS2 server and connects it with the backend |
| `code/plugin` | CS2 server plugin (SwiftlyS2) |
| `code/simulator` | Stands in for the game during development |
| `code/contracts` | Messages shared by the .NET parts |
| `code/tests` | Automated tests |
| `code/spike` | Technical check from the start of the project, will be removed |
| `docs/decisions` | Technical decisions (Croatian) |
| `docs/drafts` | Drafts of thesis chapters (Croatian) |

## Requirements

- Windows, .NET SDK 10, Node.js 26, PostgreSQL 18
- To practise in the game: a separate CS2 server copy in `C:\dev\tools\cs2-server` (about 60 GB) and SwiftlyS2 1.6.1 in `C:\dev\tools\swiftlys2-1.6.1`. Other paths go into `code/agent/UtilityLab.Agent/appsettings.json`.

The agent never touches the CS2 installation used for playing.

## First run

Save the database connection. The command asks for the password of the `postgres` user and keeps it outside the repository:

```powershell
$p = [Net.NetworkCredential]::new('', (Read-Host 'PostgreSQL password' -AsSecureString)).Password; dotnet user-secrets --project code/backend/UtilityLab.Api set ConnectionStrings:UtilityLab "Host=localhost;Database=utilitylab;Username=postgres;Password='$p'"; Remove-Variable p
```

The backend creates the database and adds the Mirage lineups when it starts.

## Run

```powershell
powershell -ExecutionPolicy Bypass -File code\start.ps1
```

Windows blocks scripts by default; the option allows only this one run.

Then open http://localhost:5173, pick a map, start the server and join it. With `-Simulator` the app runs without the game.

## Tests

```powershell
dotnet test code/tests/UtilityLab.Tests
```

API tests are skipped unless `UTILITYLAB_TEST_DB` holds a connection string without a database name. They create a temporary database and delete it afterwards.

The radar image and the first lineups come from Counter-Strike 2 (Valve).
