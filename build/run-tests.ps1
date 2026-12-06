# Compiles src/Core + tests/Core.Tests in memory with the C# compiler bundled in PowerShell 7 and runs the tests.
# No .NET SDK needed. With an SDK installed you can instead run: dotnet run --project tests/Core.Tests
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$sources = @(Get-ChildItem "$root/src/Core", "$root/tests/Core.Tests" -Recurse -Filter *.cs |
    Where-Object { $_.FullName -notmatch '[\/](bin|obj)[\/]' -and $_.Name -ne 'Program.cs' } |
    ForEach-Object FullName)
$refs = 'System.Collections', 'System.Linq', 'System.Runtime', 'System.IO', 'System.Runtime.Extensions',
        'System.Private.CoreLib', 'System.Console', 'System.Reflection', 'System.Memory'
Add-Type -Path $sources -ReferencedAssemblies $refs
$failed = [DynamicTrackAcoustics.Tests.TestRunner]::RunAll()
exit $failed
