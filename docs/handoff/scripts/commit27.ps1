Set-Location C:\Projetos\ast.comercial
Remove-Item AST.Comercial.Web\tmp-smoke.mjs -ErrorAction SilentlyContinue
$git = "C:\Program Files\Git\cmd\git.exe"
$msg = "$env:TEMP\telas\msg.txt"
$docs = @('docs/resumo-fases.md', 'docs/paridade-configuracao-ploomes.md')
$todos = (& $git status --porcelain) | ForEach-Object { $_.Substring(3).Trim('"') }
$codigo = $todos | Where-Object { $docs -notcontains $_ }
$texto = @'
Lote 4 (Fase 3): ajustes da integração

- Auditoria mascarada (LGPD): a consulta em SQL inclui a coluna NegocioId
  (nova na frente de funil); sem ela, quem não é admin recebia 500.
- Título traduzido dos campos lê Empresa.Idioma.
- Teste da auditoria filtra pelo título (a auditoria do cadastro de Campo
  usa a entidade do campo e o id dele; anotado nas pendências).
- Integradas wt/email, wt/formularios, wt/conta, wt/funil e wt/campos.
  Backend 993/993, vitest 182, e2e 89/89, smoke sem erro.
'@
[IO.File]::WriteAllText($msg, $texto, (New-Object System.Text.UTF8Encoding($false)))
& $git add -- $codigo
& $git -c user.name="Kiro" -c user.email="kiro@local" commit -q -F $msg
$hash = (& $git rev-parse --short HEAD).Trim()
foreach ($d in $docs) {
  $p = Join-Path (Get-Location) $d
  $t = [IO.File]::ReadAllText($p, [Text.Encoding]::UTF8).Replace('COMMIT27', "``$hash``")
  [IO.File]::WriteAllText($p, $t, (New-Object System.Text.UTF8Encoding($false)))
}
[IO.File]::WriteAllText($msg, "Docs: lote 4 da paridade, Fase 3 ($hash)", (New-Object System.Text.UTF8Encoding($false)))
& $git add -- $docs
& $git -c user.name="Kiro" -c user.email="kiro@local" commit -q -F $msg
& $git log -2 --format='%h %s' --output="$env:TEMP\telas\log2.txt"
& $git status --short | Out-File -Append -Encoding utf8 "$env:TEMP\telas\log2.txt"
