# ZeroStart

Reemplazo del menú Inicio de Windows 11 tipo Raycast. C# / .NET 10 / WPF + WPF-UI, SQLite, CsWin32.

## Comandos
- Build: `dotnet build ZeroStart.sln`
- Test: `dotnet test ZeroStart.sln`
- Run: `dotnet run --project src/ZeroStart.App`
- Publish: `dotnet publish src/ZeroStart.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true`
- Release (Setup + zip portable en `dist\`): `powershell -ExecutionPolicy Bypass -File installer\build.ps1` (Inno Setup 6). Subir `<Version>` en `Directory.Build.props` antes.

## Reglas no obvias
- `ZeroStart.Core` no referencia WPF ni Win32. Lo nativo va en `ZeroStart.Platform` detrás de interfaces de Core.
- P/Invoke solo con CsWin32: agregar el nombre a `src/ZeroStart.Platform/NativeMethods.txt`, sin `DllImport` a mano.
- El callback del hook de teclado (`WH_KEYBOARD_LL`) nunca bloquea: nada de I/O, locks ni UI ahí. Encolar y salir.
- La ventana launcher se crea una vez y se muestra/oculta, nunca se recrea.
- Todo dato del usuario va en `%LOCALAPPDATA%\ZeroStart` (ver `AppPaths`). Los settings se escriben de forma atómica.
- Todo texto visible va bilingüe: `L.T("Abrir", "Open")` en C# (`Core/Localization/L.cs`) y `{l:T 'Abrir', 'Open'}` en XAML (`App/Loc.cs`). Español rioplatense neutro; inglés con la terminología de Windows 11.
- Prioridad: mínimo CPU/RAM sin perder velocidad. Cumplir SPEC §Presupuesto de recursos: nada de polling ni timers en reposo, listas virtualizadas, sin Generic Host.
- Nunca usar Everything ni otro indexador externo para archivos.

## Docs
- Spec: `docs/SPEC.md` · Plan y estado: `docs/PLAN.md` · Investigación previa (fuera del repo, local): `%USERPROFILE%\Documents\ZeroStart-privado\RESEARCH.md`
- Mapa de archivos: `filemap.md` (actualizarlo al agregar o mover archivos)
