param([string]$Arquivo)
$l = Get-Content -Encoding UTF8 $Arquivo
$ini = -1
for ($i = 0; $i -lt $l.Count; $i++) {
  if ($l[$i] -match '^<<<<<<<') { $ini = $i; "------ linha $($i+1)"; if ($i -ge 2) { $l[$i-2]; $l[$i-1] } }
  if ($ini -ge 0) { $l[$i] }
  if ($l[$i] -match '^>>>>>>>') { $ini = -1 }
}
