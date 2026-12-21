$git = "C:\Program Files\Git\cmd\git.exe"
$repo = 'C:\Projetos\ast.comercial'
$base = (& $git -C $repo rev-parse --short HEAD).Trim()
"base=$base"
# Worktree novo para a frente de formulários externos
if (-not (Test-Path 'C:\Projetos\wt\formularios')) { & $git -C $repo worktree add -q -b 'wt/formularios' 'C:\Projetos\wt\formularios' HEAD }
foreach ($n in @('funil', 'campos', 'email', 'conta', 'formularios')) {
    $dir = "C:\Projetos\wt\$n"
    $sujo = & $git -C $dir status --porcelain --untracked-files=no
    if ($sujo) { "SUJO: $n"; $sujo; continue }
    # A branch antiga já foi integrada (merge --no-ff); só aponta para o HEAD atual.
    & $git -C $dir merge-base --is-ancestor "wt/$n" $base
    if ($LASTEXITCODE -ne 0) { "NAO INTEGRADA: $n"; continue }
    & $git -C $dir switch -q -C "wt/$n" $base
    Copy-Item "$repo\appsettings.Development.json" "$dir\appsettings.Development.json" -Force
    $nm = "$dir\AST.Comercial.Web\node_modules"
    if (-not (Test-Path $nm)) { New-Item -ItemType Junction -Path $nm -Target "$repo\AST.Comercial.Web\node_modules" | Out-Null }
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
    "$n -> $((& $git -C $dir rev-parse --short HEAD).Trim())"
}
