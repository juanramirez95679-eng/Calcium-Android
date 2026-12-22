Calcium Executor
================

Extract this zip anywhere, then run Calcium.exe.

Calcium.exe checks for new builds on every start and updates this folder
automatically. Scripts, autoexec, and workspace folders are preserved.

Native bridge: bin\CalciumNative.dll
Injector:      bin\CalciumInjector.exe
Payload:       bin\CalciumPayload.dll
Signer tables: bin\tables\
Host app:      CalciumExecutor.exe
Offset dump:   bin\CalciumDumper.exe
               check  <Offsets.hpp>         validate a pinned offset file
               verify <Offsets.hpp>        fetch client, verify hash + field offsets
               snapshot <Offsets.hpp> <out> dump offsets.json + C++ header
               live   <Offsets.hpp>        validate running client addresses