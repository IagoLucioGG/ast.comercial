param([string]$Filtro = "")
Set-Location C:\Projetos\ast.comercial
Remove-Item $env:TEMP\telas\teste.txt -ErrorAction SilentlyContinue
$args2 = @('test', 'tests\AST.Comercial.Tests', '--logger', 'console;verbosity=normal')
if ($Filtro) { $args2 += @('--filter', $Filtro) }
dotnet @args2 *> $env:TEMP\telas\teste.txt
"EXIT=$LASTEXITCODE" | Out-File -Append $env:TEMP\telas\teste.txt
