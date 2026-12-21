Set-Location C:\Projetos\ast.comercial
New-Item -ItemType Directory -Force -Path "$env:TEMP\telas" | Out-Null
$git = "C:\Program Files\Git\cmd\git.exe"
$msg = "$env:TEMP\telas\msg.txt"
$docs = @('docs/resumo-fases.md', 'docs/aceite/00-indice.md', 'docs/handoff/HANDOFF.md')
$todos = (& $git status --porcelain) | ForEach-Object { $_.Substring(3).Trim('"') }
$codigo = $todos | Where-Object { $docs -notcontains $_ }
$texto = @'
Aceite do cliente: ajustes da integração

- Revisões simultâneas da mesma proposta: trava por número no banco
  (pg_advisory_xact_lock) e confere de novo a revisão atual.
- E2E de aceite rodados pela primeira vez: 5 ajustes nos próprios testes
  (rotas que devolvem array ou { itens }, botão com ícone, título repetido,
  acento escapado, link duplicado); helper lista() em e2e/apoio.ts.
- Scripts de apoio do handoff: resumo-aceite, titulos-aceite, erros-e2e.
- Integradas wt/conta, wt/funil, wt/campos, wt/formularios e wt/email.
  Backend 1090/1090, vitest 217, e2e 104/104.
'@
[IO.File]::WriteAllText($msg, $texto, (New-Object System.Text.UTF8Encoding($false)))
& $git add -- $codigo
& $git -c user.name="Kiro" -c user.email="kiro@local" commit -q -F $msg
$hash = (& $git rev-parse --short HEAD).Trim()
$p = Join-Path (Get-Location) 'docs/resumo-fases.md'
$t = [IO.File]::ReadAllText($p, [Text.Encoding]::UTF8).Replace('COMMIT28', "``$hash``")
[IO.File]::WriteAllText($p, $t, (New-Object System.Text.UTF8Encoding($false)))
[IO.File]::WriteAllText($msg, "Docs: índice do aceite do cliente e handoff atualizado ($hash)", (New-Object System.Text.UTF8Encoding($false)))
& $git add -- $docs
& $git -c user.name="Kiro" -c user.email="kiro@local" commit -q -F $msg
& $git log -3 --format='%h %s' --output="C:\Projetos\ast.comercial\docs\handoff\ultimo-commit.txt"
