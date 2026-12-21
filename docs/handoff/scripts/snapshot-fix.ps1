# Resolve conflito no AppDbContextModelSnapshot: fica com o lado atual (HEAD) e regenera o snapshot pelo modelo.
Set-Location C:\Projetos\ast.comercial
$git = "C:\Program Files\Git\cmd\git.exe"
$snap = 'Infrastructure/Data/Migrations/AppDbContextModelSnapshot.cs'
& $git checkout --ours -- $snap
dotnet build -v q -nologo *> "$env:TEMP\telas\build.txt"
if ($LASTEXITCODE -ne 0) { "BUILD FALHOU"; Get-Content "$env:TEMP\telas\build.txt" | Select-String ' error ' | Select-Object -First 10; exit 1 }
$env:PATH += ";$env:USERPROFILE\.dotnet\tools"
dotnet ef migrations add ZzTmpSnapshot --no-build *> "$env:TEMP\telas\ef.txt"
if ($LASTEXITCODE -ne 0) { "EF FALHOU"; Get-Content "$env:TEMP\telas\ef.txt" -Tail 10; exit 1 }
$tmp = Get-ChildItem Infrastructure/Data/Migrations -Filter '*_ZzTmpSnapshot*.cs'
"Migração temporária (apagada): " + (($tmp | ForEach-Object { $_.Name }) -join ', ')
Select-String -Path ($tmp | Where-Object { $_.Name -notmatch 'Designer' }).FullName -Pattern 'CreateTable|AddColumn' | ForEach-Object { '  ' + $_.Line.Trim() }
$tmp | ForEach-Object { Remove-Item $_.FullName }
dotnet build -v q -nologo *> "$env:TEMP\telas\build.txt"
dotnet ef migrations has-pending-model-changes --no-build *> "$env:TEMP\telas\pend.txt"
"PENDENTE=$LASTEXITCODE"; Get-Content "$env:TEMP\telas\pend.txt" | Select-Object -Last 1
& $git add -- $snap
