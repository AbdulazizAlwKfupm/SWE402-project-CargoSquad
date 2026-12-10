param(
    [Parameter(Mandatory=$true)][string]$UnityEditor,
    [switch]$SkipTests,
    [switch]$FullPlayMode
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$project = Join-Path $repo 'CargoSquad'
$evidence = Join-Path $project 'ValidationResults/Phase3'
New-Item -ItemType Directory -Path $evidence -Force | Out-Null
if (Get-Process Unity -ErrorAction SilentlyContinue) {
    throw 'Close Unity before using the command-line validation/build pipeline.'
}
function Invoke-Unity([string[]]$Extra) {
    $arguments = @('-projectPath', ('"' + $project + '"')) + $Extra
    $process = Start-Process -FilePath $UnityEditor -ArgumentList $arguments -WindowStyle Hidden -PassThru
    $process.WaitForExit()
    if ($process.ExitCode -ne 0) { throw "Unity failed with exit code $($process.ExitCode). Read the selected log." }
}
if (-not $SkipTests) {
    foreach ($platform in @('EditMode','PlayMode')) {
        $xml = Join-Path $evidence ($platform + '.xml')
        $testArgs = @('-runTests','-testPlatform',$platform,'-testResults',('"'+$xml+'"'),'-logFile',('"'+(Join-Path $evidence ($platform+'.log'))+'"'))
        if ($platform -eq 'PlayMode' -and -not $FullPlayMode) {
            $filter = (Get-Content (Join-Path $PSScriptRoot 'production-tests.txt') -Raw).Trim()
            $testArgs += @('-testFilter', ('"' + $filter + '"'))
        }
        # Rendering/animation fixtures yield WaitForEndOfFrame, which needs a rendered Editor.
        if ($platform -eq 'EditMode') { $testArgs = @('-batchmode') + $testArgs }
        Invoke-Unity $testArgs
        [xml]$result = Get-Content -LiteralPath $xml
        if ([int]$result.'test-run'.failed -gt 0) { throw "$platform has failing tests. Do not publish." }
    }
}
Invoke-Unity @('-batchmode','-executeMethod','CargoSquad.Editor.Phase3Build.WindowsRelease','-quit','-logFile',('"'+(Join-Path $evidence 'build.log')+'"'))
Write-Output ('Build: ' + (Join-Path $project 'Builds/Phase3/Windows/CargoSquad.exe'))
Write-Output 'Run the packaged executable, review evidence and complete docs/phase3/release_checklist.md before publication.'
