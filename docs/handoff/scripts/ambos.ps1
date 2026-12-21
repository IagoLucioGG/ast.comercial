param([string]$Arquivo)
# Resolve conflitos de merge mantendo os dois lados (HEAD primeiro). Preserva o fim de linha do arquivo.
$bruto = [IO.File]::ReadAllText($Arquivo, [Text.Encoding]::UTF8)
$nl = if ($bruto.Contains("`r`n")) { "`r`n" } else { "`n" }
$linhas = $bruto -split "`r?`n"
$saida = New-Object System.Collections.Generic.List[string]
foreach ($l in $linhas) {
    if ($l -match '^<<<<<<< ' -or $l -match '^=======$' -or $l -match '^>>>>>>> ') { continue }
    $saida.Add($l)
}
[IO.File]::WriteAllText($Arquivo, ($saida -join $nl), (New-Object System.Text.UTF8Encoding($false)))
