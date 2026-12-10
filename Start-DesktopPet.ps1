$ErrorActionPreference = 'Stop'
$exe = Join-Path $PSScriptRoot 'DesktopPet.exe'
if (!(Test-Path -LiteralPath $exe -PathType Leaf)) {
    throw "Missing $exe"
}

$petNames = 'DesktopPet', 'DesktopPet-Updated', 'DesktopPet-RightClick', 'DesktopPet-Next'
$petPaths = foreach ($name in $petNames) { Join-Path $PSScriptRoot "$name.exe" }
$session = [Diagnostics.Process]::GetCurrentProcess().SessionId
foreach ($pet in Get-Process -Name $petNames -ErrorAction SilentlyContinue) {
    if ($pet.SessionId -ne $session -or $pet.Path -notin $petPaths) { continue }
    Stop-Process -InputObject $pet
    if (!$pet.WaitForExit(5000)) { throw "The previous Desktop Pet did not close." }
}

$update = Join-Path $PSScriptRoot 'DesktopPet-Next.exe'
if (Test-Path -LiteralPath $update -PathType Leaf) {
    Copy-Item -LiteralPath $update -Destination $exe -Force
    Remove-Item -LiteralPath $update
}

$pet = Start-Process -FilePath $exe -PassThru
if ($pet.WaitForExit(1500)) {
    throw "Desktop Pet exited during startup (code $($pet.ExitCode))."
}


