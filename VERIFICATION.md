# RouteWatch Verification Record

**Date:** 2026-11-30  
**Platform:** Windows x64, .NET 10.0.400 SDK

## Automated checks

Build command: `dotnet build RouteWatch.sln --no-restore --verbosity minimal`  
**Build result:** Succeeded with 0 warnings and 0 errors.

Test command: `dotnet test RouteWatch.sln --no-build --no-restore --verbosity minimal`

**Result:** Passed; 10 passed, 0 failed, 0 skipped. The 10 include TC-01 through TC-08, the supplied non-assessed HTTP-handler example, and a regression check that upgrades the starter's non-unique SQLite index while retaining the latest record for each shipment identity.

## MA-01 - Responsive external operations

- Started the included HubLink service on `http://127.0.0.1:5080` and refreshed BR-001 with **Use delay test (MA-01)** enabled.
- While the request showed the ten-second loading message and disabled refresh controls, opened and changed the status filter. The window remained interactive; the request completed with five shipments and the summary showed 5 total, 1 Pending, 2 InTransit, 1 Delivered, and 1 Exception.
- Stopped the local service and refreshed again. RouteWatch showed a connection failure and kept the five saved shipments visible, without reporting a successful refresh.

## MA-02 - Self-contained release

- Published to `publish\win-x64` with `-r win-x64 --self-contained true`; publishing completed successfully.
- The 243-file folder includes `RouteWatch.Desktop.exe`, `appsettings.json`, `hostfxr.dll`, `hostpolicy.dll`, `coreclr.dll`, and the required application dependencies.
- Launched the published executable outside Visual Studio, browsed the saved BR-001 records, closed the app, and reopened it. The same five records loaded after restart.
- The package contents provide the .NET runtime. This check ran on the development computer, which also has .NET 10 installed; a second computer without .NET installed was not available for an additional launch check.

## Dependency audit

`dotnet list .\RouteWatch.Desktop\RouteWatch.Desktop.csproj package --vulnerable --include-transitive` reported no vulnerable packages after updating the transitive `Tmds.DBus.Protocol` dependency to patched version 0.21.3 for [GHSA-xrw6-gwf8-vvr9](https://github.com/advisories/GHSA-xrw6-gwf8-vvr9).
