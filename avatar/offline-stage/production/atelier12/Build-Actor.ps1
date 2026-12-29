#Requires -Version 7.2
param([Parameter(Mandatory)][string]$Root,[Parameter(Mandatory)][string]$Work,[string]$AudioRoot=$Root,[switch]$OnlyBuild)
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
$Root=[IO.Path]::GetFullPath($Root)
$Work=[IO.Path]::GetFullPath($Work)
if($Root -eq $env:AMADEUS_ROOT){throw 'Run the builder against a fresh project copy.'}
$P=$PSScriptRoot
$studio=Join-Path $Root 'avatar\offline-stage'
$HF=Join-Path $Work 'high'
$LF=Join-Path $Work 'low'
Push-Location -LiteralPath $P
try{
 if(!$OnlyBuild){
   node performance/bind11.cjs "--root=$Root" "--source=$Work\pages" "--compact=$Work\pages-low" "--raw=$HF" "--raw-compact=$LF"
   node performance/posters.cjs "--root=$Root" "--proof=$Work\board"
   node performance/viewer-study.cjs "--root=$Root" "--views=$Work\views" --original=1 "--audioRoot=$AudioRoot" "--timing=$Work\clock\timing.json" --jobs=2
 }
 & "$Root\desktop\build.ps1"
 & "$Root\integration\build-product.ps1" -Install
 python -B "$P\qa\verify_release.py" "$Root" --all-pages --voices --expect-version 20261229.12
 node "$P\qa\joins.cjs" "--stage=$Root" "--product=$Root" "--out=$Work\joins.json" --all
 node "$P\qa\held.cjs" "--stage=$Root" "--product=$Root"
}finally{Pop-Location}

