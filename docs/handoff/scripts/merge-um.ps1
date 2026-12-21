param([string]$Nome)
Set-Location C:\Projetos\ast.comercial
$git = "C:\Program Files\Git\cmd\git.exe"
$saida = & $git -c user.name="Kiro" -c user.email="kiro@local" merge -q --no-ff -m "Integra wt/$Nome (lote 4, Fase 3)" "wt/$Nome" 2>&1
$conf = & $git diff --name-only --diff-filter=U
if (-not $conf) { "OK $Nome"; exit 0 }
"CONFLITOS em $Nome"; $conf
