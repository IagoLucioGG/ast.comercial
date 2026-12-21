param([string]$Prefixo = 'AUT')
Set-Location C:\Projetos\ast.comercial\docs\aceite
foreach ($f in (Get-ChildItem *.md | Where-Object { $_.Name -match '^0[1-5]' })) {
  Get-Content -Encoding UTF8 $f.FullName | Where-Object { $_ -match "^#{2,5}\s+\**\s*$Prefixo-" } | ForEach-Object { $_.Trim() }
}
