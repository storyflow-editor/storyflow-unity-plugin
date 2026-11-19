param(
    [string]$UnityPath = 'C:\Program Files\Unity\Hub\Editor\2022.3.62f3\Editor\Unity.exe',
    [string]$Workspace = (Join-Path $env:TEMP 'storyflow-reconcile-unity-2022'),
    [string]$Logs = $Workspace,
    [int]$TimeoutMinutes = 30
)
$ErrorActionPreference = 'Stop'
$packageRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$Workspace = [IO.Path]::GetFullPath($Workspace)
$Logs = [IO.Path]::GetFullPath($Logs)
New-Item -ItemType Directory -Force -Path "$Workspace\Assets\Tests", "$Workspace\Packages", "$Workspace\ProjectSettings", $Logs | Out-Null
$dependencies = [ordered]@{
    'com.storyflow.unity' = 'file:' + $packageRoot.Replace('\','/')
    'com.unity.test-framework' = '1.1.33'
    'com.unity.ugui' = '1.0.0'
}
$builtIn = Join-Path (Split-Path $UnityPath) 'Data\Resources\PackageManager\BuiltInPackages'
Get-ChildItem -LiteralPath $builtIn -Directory | Where-Object { $_.Name -like 'com.unity.modules.*' } | ForEach-Object { $dependencies[$_.Name] = '1.0.0' }
@{ dependencies = $dependencies } | ConvertTo-Json -Depth 10 | Set-Content "$Workspace\Packages\manifest.json"
Copy-Item "$PSScriptRoot\ReconcileUnityTests.cs" "$Workspace\Assets\Tests\ReconcileUnityTests.cs"
'{"name":"StoryFlow.ReconcileEngineTests","references":["StoryFlow.Runtime","StoryFlow.Editor","Unity.TextMeshPro"],"includePlatforms":["Editor"],"optionalUnityReferences":["TestAssemblies"],"overrideReferences":true,"precompiledReferences":["nunit.framework.dll"]}' | Set-Content "$Workspace\Assets\Tests\StoryFlow.ReconcileEngineTests.asmdef"
$results = "$Logs\reconcile-results.xml"
Remove-Item -LiteralPath $results -ErrorAction SilentlyContinue
$arguments = @('-batchmode','-nographics','-projectPath', ('"' + $Workspace + '"'), '-logFile', ('"' + "$Logs\reconcile-tests.log" + '"'), '-runTests','-testPlatform','EditMode','-testResults', ('"' + $results + '"'))
$process = Start-Process -FilePath $UnityPath -ArgumentList $arguments -WindowStyle Hidden -PassThru
Write-Output "Unity started hidden, PID $($process.Id)"
if (!$process.WaitForExit($TimeoutMinutes * 60000)) {
    # Only the editor this script started
    Stop-Process -Id $process.Id -Force
    throw "Unity did not finish within $TimeoutMinutes minutes. See $Logs\reconcile-tests.log"
}
if (!(Test-Path -LiteralPath $results)) { throw "Unity exited $($process.ExitCode) without test results. See $Logs\reconcile-tests.log" }
[xml]$xml = Get-Content -LiteralPath $results
foreach ($case in $xml.SelectNodes('//test-case')) { Write-Output "$($case.result)  $($case.name)" }
Write-Output "Reconcile tests: $($xml.'test-run'.passed)/$($xml.'test-run'.total) passed"
if ([int]$xml.'test-run'.failed -gt 0 -or [int]$xml.'test-run'.total -eq 0) { throw "Reconcile tests failed. See $results" }
Write-Output "Evidence: $Logs"
