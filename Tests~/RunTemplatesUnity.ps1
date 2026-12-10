param(
    [string]$UnityPath = 'C:\Program Files\Unity\Hub\Editor\2022.3.62f3\Editor\Unity.exe',
    [string]$Workspace = (Join-Path $env:TEMP 'storyflow-templates-unity-2022'),
    [switch]$InputSystem,
    # 1.7.0 doesn't compile on Unity 6.6, which makes its untyped TreeView an error; give that 1.20.0, its own minimum.
    [string]$InputSystemVersion = '1.7.0'
)
# The template tests (Tests~\Templates) in a disposable Unity project. The package goes in as an embedded copy, so no
# run writes into this checkout. Unity runs hidden, twice: the setup readies the project, then the PlayMode tests run.
$ErrorActionPreference = 'Stop'
$packageRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$Workspace = [IO.Path]::GetFullPath($Workspace)
$package = "$Workspace\Packages\com.storyflow.unity"
$tests = "$Workspace\Assets\Tests"
$setup = "$Workspace\Assets\Editor"
$fixtures = "$Workspace\TemplateFixtures"
$timeoutMinutes = 30

# This editor's version and revision, for ProjectVersion.txt below. Unity.exe's product version is <version>_<revision>.
$productVersion = (Get-Item -LiteralPath $UnityPath).VersionInfo.ProductVersion
if ($productVersion -notmatch '^(\d+\.\d+\.\d+[a-z]\d+)_([0-9a-f]+)$') {
    throw "Can't tell which Unity version $UnityPath is: its product version is '$productVersion', not <version>_<revision>."
}
$projectVersion = "m_EditorVersion: $($Matches[1])`nm_EditorVersionWithRevision: $($Matches[1]) ($($Matches[2]))`n"

# The package as a user gets it: no .git and none of the ~ folders Unity skips.
function Copy-Package([string]$From, [string]$To) {
    New-Item -ItemType Directory -Force -Path $To | Out-Null
    foreach ($item in Get-ChildItem -LiteralPath $From -Force) {
        if ($item.Name -eq '.git') { continue }
        if (!$item.PSIsContainer) { Copy-Item -LiteralPath $item.FullName -Destination (Join-Path $To $item.Name) }
        elseif (!$item.Name.EndsWith('~')) { Copy-Package $item.FullName (Join-Path $To $item.Name) }
    }
}

$builtIn = Join-Path (Split-Path $UnityPath) 'Data\Resources\PackageManager\BuiltInPackages'
# A package's version as this Unity ships it, else $Otherwise.
function Get-BuiltInVersion([string]$Name, [string]$Otherwise) {
    $manifest = Join-Path $builtIn "$Name\package.json"
    if (Test-Path -LiteralPath $manifest) { return (Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json).version }
    return $Otherwise
}

# Unity hidden in batch mode without graphics. Gives its exit code; a run past the timeout is stopped and throws.
function Invoke-Unity([string]$Name, [string[]]$Extra) {
    $log = "$Workspace\$Name.log"
    $arguments = @('-batchmode', '-nographics', '-projectPath', ('"' + $Workspace + '"'), '-logFile', ('"' + $log + '"')) + $Extra
    $started = Get-Date
    $process = Start-Process -FilePath $UnityPath -ArgumentList $arguments -WindowStyle Hidden -PassThru
    # Holding the handle keeps the exit code readable once the process is gone.
    $null = $process.Handle
    if (!$process.WaitForExit($timeoutMinutes * 60000)) {
        # Only the editor this script started
        Stop-Process -Id $process.Id -Force
        throw "Unity $Name did not finish within $timeoutMinutes minutes. See $log"
    }
    Write-Host ('Unity {0} exited {1} after {2:0} s' -f $Name, $process.ExitCode, ((Get-Date) - $started).TotalSeconds)
    return $process.ExitCode
}

# The compiler errors in a run's log, each once.
function Show-CompileErrors([string]$Name) {
    Select-String -LiteralPath "$Workspace\$Name.log" -Pattern 'error CS\d+' |
        ForEach-Object { $_.Line.Trim() } | Select-Object -Unique | Select-Object -First 20 | ForEach-Object { Write-Host $_ }
}

foreach ($folder in @($package, $tests, $setup, $fixtures)) {
    if (Test-Path -LiteralPath $folder) { Remove-Item -LiteralPath $folder -Recurse -Force }
}
New-Item -ItemType Directory -Force -Path $tests, $setup, $fixtures, "$Workspace\ProjectSettings" | Out-Null
Copy-Package $packageRoot $package

$dependencies = [ordered]@{
    'com.unity.test-framework' = Get-BuiltInVersion 'com.unity.test-framework' '1.1.33'
    'com.unity.ugui' = Get-BuiltInVersion 'com.unity.ugui' '1.0.0'
}
if ($InputSystem) { $dependencies['com.unity.inputsystem'] = $InputSystemVersion }
Get-ChildItem -LiteralPath $builtIn -Directory | Where-Object { $_.Name -like 'com.unity.modules.*' } | ForEach-Object { $dependencies[$_.Name] = '1.0.0' }
@{ dependencies = $dependencies } | ConvertTo-Json -Depth 10 | Set-Content "$Workspace\Packages\manifest.json"
# Without ProjectVersion.txt Unity opens the workspace as a new project and adds its new-project packages (Ads,
# Analytics, Purchasing and more) to the manifest. Written for this editor, as Unity writes it, the first open is an
# existing project's.
$projectVersionFile = "$Workspace\ProjectSettings\ProjectVersion.txt"
if (!(Test-Path -LiteralPath $projectVersionFile)) { [IO.File]::WriteAllText($projectVersionFile, $projectVersion) }

foreach ($file in Get-ChildItem -LiteralPath "$PSScriptRoot\Templates" -File | Where-Object { $_.Extension -eq '.cs' }) {
    $destination = if ($file.Name -eq 'StoryFlowTemplateTestSetup.cs') { $setup } else { $tests }
    Copy-Item -LiteralPath $file.FullName -Destination $destination
}
Copy-Item -LiteralPath "$PSScriptRoot\Fixtures\dialogue-log-v1" -Destination $fixtures -Recurse
Copy-Item -LiteralPath "$PSScriptRoot\Fixtures\wheel-golden.json" -Destination $fixtures
'{"name":"StoryFlow.TemplateTests","references":["StoryFlow.Runtime","StoryFlow.Templates","Unity.TextMeshPro","UnityEngine.UI","UnityEngine.TestRunner","Unity.InputSystem"],"overrideReferences":true,"precompiledReferences":["nunit.framework.dll","Newtonsoft.Json.dll"],"autoReferenced":false,"defineConstraints":["UNITY_INCLUDE_TESTS"],"versionDefines":[{"name":"com.unity.inputsystem","expression":"1.0.0","define":"STORYFLOW_INPUT_SYSTEM"}]}' | Set-Content "$tests\StoryFlow.TemplateTests.asmdef"
'{"name":"StoryFlow.TemplateTestSetup","references":["Unity.TextMeshPro"],"includePlatforms":["Editor"]}' | Set-Content "$setup\StoryFlow.TemplateTestSetup.asmdef"

$setupArguments = @('-executeMethod', 'StoryFlowTemplateTestSetup.Prepare')
if ($InputSystem) { $setupArguments += '-sfInputSystem' }
if ((Invoke-Unity 'setup' $setupArguments) -ne 0) {
    Show-CompileErrors 'setup'
    throw "The Unity setup failed. See $Workspace\setup.log"
}

$results = "$Workspace\results.xml"
Remove-Item -LiteralPath $results -ErrorAction SilentlyContinue
$exitCode = Invoke-Unity 'tests' @('-runTests', '-testPlatform', 'PlayMode', '-testResults', ('"' + $results + '"'))
if (!(Test-Path -LiteralPath $results)) {
    Show-CompileErrors 'tests'
    throw "Unity exited $exitCode without test results. See $Workspace\tests.log"
}
[xml]$xml = Get-Content -LiteralPath $results
foreach ($case in $xml.SelectNodes('//test-case')) {
    Write-Output "$($case.result)  $($case.fullname)"
    $failure = $case.SelectSingleNode('failure/message')
    if ($null -ne $failure) { Write-Output $failure.InnerText.Trim() }
}
$run = $xml.'test-run'
Write-Output "Unity template tests: $($run.passed)/$($run.total) passed"
# Every test passes: a skipped or inconclusive one fails the run as a failed one does, and so does Unity's own exit code.
if ([int]$run.total -eq 0 -or [int]$run.passed -ne [int]$run.total -or $exitCode -ne 0) {
    throw "Unity template tests failed ($($run.passed) of $($run.total) passed, Unity exited $exitCode). See $results"
}
Write-Output "Evidence: $Workspace"
