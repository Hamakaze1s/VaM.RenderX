#requires -Version 7.2
param([Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$v = [IO.File]::ReadAllText((Join-Path (Split-Path $PSScriptRoot) VERSION)).Trim()
if ($v -cnotmatch '^((?:0|[1-9]\d*)\.(?:0|[1-9]\d*)\.(?:0|[1-9]\d*))(?:-(?:alpha|beta|rc)\.[1-9]\d*)?$') {
    throw 'Expected X.Y.Z or X.Y.Z-{alpha,beta,rc}.N in VERSION'
}
$numeric = $Matches[1]
$file = Join-Path $OutputDirectory BuildVersion.g.cs
@"
[assembly: System.Reflection.AssemblyVersion("$numeric.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("$v")]
namespace RenderX {
    internal static class BuildVersion {
        internal const string Numeric = "$numeric";
        internal const string Display = "v$v";
    }
}
"@ | Set-Content -LiteralPath $file -Encoding utf8NoBOM
$file
