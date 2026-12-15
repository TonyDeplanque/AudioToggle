# Affiche la version d'AudioToggle (ex. 1.0.3), lue dans src\AssemblyInfo.cs.
# Utilisé par release.cmd et par le workflow GitHub : un seul endroit, un seul motif de lecture.
$file = Join-Path $PSScriptRoot '..\src\AssemblyInfo.cs'
$match = Select-String -Path $file -Pattern 'AssemblyVersion\("(\d+)\.(\d+)\.(\d+)'
if (-not $match) { throw "AssemblyVersion introuvable dans $file" }
$groups = $match.Matches[0].Groups
"$($groups[1].Value).$($groups[2].Value).$($groups[3].Value)"
