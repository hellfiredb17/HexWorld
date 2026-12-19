[CmdletBinding()]
param([string]$Tag = $env:VERSION)

$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrEmpty($Tag)) {
    $Tag = 'latest'
}

$root = Split-Path -Parent $PSScriptRoot
docker build --file "$PSScriptRoot/Dockerfile" --tag "hawknet-server:$Tag" $root
if ($LASTEXITCODE -ne 0) {
    throw "Docker build failed with exit code $LASTEXITCODE."
}
