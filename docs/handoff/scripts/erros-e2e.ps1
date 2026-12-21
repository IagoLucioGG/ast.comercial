param([string]$Arquivo = "$env:TEMP\telas\e2e75.txt", [int]$Linhas = 14)
# Mostra, para cada teste com falha no relatório do Playwright, o bloco de erro (mensagem e local).
$l = Get-Content -Encoding UTF8 $Arquivo
for ($i = 0; $i -lt $l.Count; $i++) {
  if ($l[$i] -match '^\s+\d+\) \[telas\]') {
    '=' * 60
    $fim = [Math]::Min($l.Count - 1, $i + $Linhas)
    $l[$i..$fim] | Where-Object { $_.Trim() -ne '' } | ForEach-Object { $_.Substring(0, [Math]::Min(190, $_.Length)) }
  }
}
