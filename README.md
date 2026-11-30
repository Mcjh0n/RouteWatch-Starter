# RouteWatch - Performance Task 6

**Pair members:** [Add both students' names before submission]

## Requirements

- Windows x64
- .NET 10 SDK for build, test, and publish
- Visual Studio with .NET desktop development support, or the .NET CLI

## Build and test

From this folder, run:

```powershell
dotnet restore RouteWatch.sln
dotnet build RouteWatch.sln
dotnet test RouteWatch.sln
```

The eight required xUnit cases use fake HTTP responses and temporary SQLite databases. They do not need HubLink or a live API.

## Run and configure

```powershell
dotnet run --project .\RouteWatch.Desktop
```

At startup, the app reads `RouteWatch.Desktop\appsettings.json` beside the executable. Set `ApiBaseAddress` and `DefaultBranch` there, or edit the service address and branch in the window for the current session. Local data is stored under `%LOCALAPPDATA%\RouteWatch-Student\shipments.db`.

## Manual service checks

The student package includes `HubLink-Local-Server`. Start `Start-HubLink.cmd` and keep the service running while using RouteWatch. Use `http://127.0.0.1:5080` and `BR-001` in the app. If port 5080 is occupied, use `Start-HubLink-5081.cmd` and port 5081. The **Use delay test (MA-01)** checkbox selects the supplied ten-second delay endpoint; clear it afterward.

## Publish a self-contained Windows release

```powershell
dotnet publish .\RouteWatch.Desktop\RouteWatch.Desktop.csproj `
    -c Release -r win-x64 --self-contained true -o .\publish\win-x64
```

Distribute the entire `publish\win-x64` folder. Launch `RouteWatch.Desktop.exe` from that folder, outside Visual Studio.

## AI assistance

AI assistance was used to implement and review the test cases, repair application behavior, and prepare the verification documentation. The pair should review the changes and be prepared to explain them.
