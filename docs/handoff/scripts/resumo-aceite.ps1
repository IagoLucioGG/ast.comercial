Set-Location C:\Projetos\ast.comercial\docs\aceite
foreach ($f in (Get-ChildItem *.md | Where-Object { $_.Name -match '^0[1-5]' })) {
  $t = [IO.File]::ReadAllText($f.FullName, [Text.Encoding]::UTF8)
  $ids = [regex]::Matches($t, '(?m)^#{2,5}\s+\**\s*([A-Z]{3}(?:-[A-Z]{3})?-\d{2})') | ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique
  "{0}: linhas={1} cenarios={2}" -f $f.Name, (Get-Content $f.FullName -Encoding UTF8).Count, @($ids).Count
  "  primeiro={0} ultimo={1}" -f ($ids | Select-Object -First 1), ($ids | Select-Object -Last 1)
  [regex]::Matches($t, '(?m)^#{1,3}\s+(.+)$') | ForEach-Object { '  # ' + $_.Groups[1].Value } | Select-Object -First 14
}
