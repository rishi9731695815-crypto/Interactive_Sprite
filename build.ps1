param([string]$Output = 'DesktopPet.exe')

$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    & $compiler /nologo /optimize+ /target:winexe /out:$Output /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /resource:sprite-sheet.png,SpriteSheet /resource:shiro-sheet.png,ShiroSheet /resource:chibi-sheet.png,ChibiSheet /resource:chase-sheet.png,ChaseSheet /resource:bear-sheet.png,BearSheet /resource:rabbit-sheet.png,RabbitSheet /resource:brand-icons/github.png,Brand.GitHub /resource:brand-icons/youtube.png,Brand.YouTube /resource:brand-icons/whatsapp.png,Brand.WhatsApp /resource:brand-icons/gmail.png,Brand.Gmail /resource:brand-icons/drive.png,Brand.Drive /resource:brand-icons/supercell.png,Brand.Supercell SpriteAtlas.cs DesktopPet.cs PetCard.cs WebsiteIcons.cs
    if ($LASTEXITCODE -ne 0) { throw 'DesktopPet compilation failed.' }
} finally {
    Pop-Location
}






