# Extrai as seções "Pendências e riscos" (7) e "Lacunas" (6) dos documentos de aceite.
Set-Location C:\Projetos\ast.comercial\docs\aceite
foreach ($f in (Get-ChildItem *.md | Where-Object { $_.Name -match '^0[1-5]' })) {
  '=' * 30 + ' ' + $f.Name
  $l = Get-Content -Encoding UTF8 $f.FullName
  $dentro = $false
  foreach ($linha in $l) {
    if ($linha -match '^##\s+7\.') { $dentro = $true }
    elseif ($linha -match '^##\s+\d+\.' -and $dentro) { $dentro = $false }
    if ($dentro -and $linha.Trim() -ne '') { $linha }
  }
}
