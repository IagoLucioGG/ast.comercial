$ErrorActionPreference = 'Stop'
$git = "C:\Program Files\Git\cmd\git.exe"
$repo = 'C:\Projetos\ast.comercial'
$nomes = @('seguranca', 'email', 'funil', 'campos', 'conta')
New-Item -ItemType Directory -Force -Path C:\Projetos\wt | Out-Null
foreach ($n in $nomes) {
    $dir = "C:\Projetos\wt\$n"
    if (-not (Test-Path $dir)) { & $git -C $repo worktree add -q -b "wt/$n" $dir HEAD }
    Copy-Item "$repo\appsettings.Development.json" "$dir\appsettings.Development.json" -Force
    $nm = "$dir\AST.Comercial.Web\node_modules"
    if (-not (Test-Path $nm)) { New-Item -ItemType Junction -Path $nm -Target "$repo\AST.Comercial.Web\node_modules" | Out-Null }
    # Script de teste do worktree: banco prÃ³prio ast_comercial_<n>_testes, saÃ­da em teste.txt na raiz do worktree.
    $script = @"
param([string]`$Filtro = "")
Set-Location $dir
`$json = Get-Content -Raw -Encoding UTF8 appsettings.Development.json | ConvertFrom-Json
`$env:AST_TESTES_CONEXAO = (`$json.ConnectionStrings.DefaultConnection -replace '(?i)Database=[^;]*', 'Database=ast_comercial_${n}_testes') + ';Include Error Detail=true'
Remove-Item teste.txt -ErrorAction SilentlyContinue
`$a = @('test', 'tests\AST.Comercial.Tests', '--logger', 'console;verbosity=normal')
if (`$Filtro) { `$a += @('--filter', `$Filtro) }
dotnet @a *> teste.txt
"EXIT=`$LASTEXITCODE" | Out-File -Append teste.txt
"@
    [IO.File]::WriteAllText("$dir\teste-wt.ps1", $script, (New-Object System.Text.UTF8Encoding($true)))
}
# Ignorar os arquivos locais do worktree
$ex = "$repo\.git\info\exclude"
if (-not (Select-String -Path $ex -Pattern 'teste-wt.ps1' -Quiet -ErrorAction SilentlyContinue)) { Add-Content $ex "`n/teste-wt.ps1`n/teste.txt" }
& $git -C $repo worktree list
