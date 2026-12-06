param([switch]$RepairProbeShader)
$ErrorActionPreference = 'Stop'
# Unity's managed shader importer cannot read the 278-character absolute path
# on this workspace. SUBST keeps the files/Git checkout in place and shortens
# the path seen by Unity. Do not change/remove the mapping while Unity is open.
$projectDirectory = Join-Path $PSScriptRoot '3DGB-Final Project-Loot for Loop for'
$versionText = Get-Content -LiteralPath (Join-Path $projectDirectory 'ProjectSettings/ProjectVersion.txt')
$editorVersion = ($versionText | Where-Object { $_ -match '^m_EditorVersion: ' }) -replace '^m_EditorVersion: ', ''
$editorExecutable = Join-Path $env:ProgramFiles "Unity/Hub/Editor/$editorVersion/Editor/Unity.exe"
if (!(Test-Path -LiteralPath $editorExecutable)) { throw "Unity $editorVersion was not found: $editorExecutable" }
$existing = @(Get-Process Unity -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowTitle -like '3DGB-Final Project-Loot for Loop for -*' })
if ($existing.Count) { throw 'Close this project in Unity before launching it through the short path.' }
$drive = $null
foreach ($line in (& subst.exe)) {
    if ($line -match '^([A-Z]:)\\: => (.+)$' -and $Matches[2].TrimEnd('\') -ieq $PSScriptRoot.TrimEnd('\')) { $drive = $Matches[1]; break }
}
if (!$drive) {
    foreach ($letter in @('Q','R','S','T','U','V','W','X','Y','Z')) {
        if (!(Test-Path "$letter`:\")) { $drive = "$letter`:"; break }
    }
    if (!$drive) { throw 'No free drive letter for a short Unity project path.' }
    & subst.exe $drive $PSScriptRoot
    if ($LASTEXITCODE -ne 0) { throw 'Could not create the short project path.' }
}
$reportDirectory = Join-Path $PSScriptRoot '.utmp/ProbeShader'
New-Item -ItemType Directory -Force -Path $reportDirectory | Out-Null
$shortProject = "$drive/3DGB-Final Project-Loot for Loop for"
$editorArguments = @('-projectPath', ('"' + $shortProject + '"'), '-logFile', ('"' + (Join-Path $reportDirectory 'short-path-editor.log') + '"'))
if ($RepairProbeShader) {
    $editorArguments += @('-executeMethod', 'ProbeShaderValidation.Reimport', '-probeReportRoot', ('"' + $reportDirectory + '"'))
}
Start-Process -FilePath $editorExecutable -ArgumentList $editorArguments -WorkingDirectory $shortProject -WindowStyle Hidden
Write-Output "Opened the existing project through $shortProject (Unity $editorVersion). Use this launcher for subsequent sessions."
