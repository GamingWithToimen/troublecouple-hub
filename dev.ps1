# Developer commands for Windows. Usage: ./dev.ps1 up | down | logs | migrate | test | test-server | test-web | lint | e2e
param([Parameter(Mandatory = $true)][ValidateSet('up', 'down', 'logs', 'migrate', 'test', 'test-server', 'test-web', 'lint', 'e2e')][string]$Command)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

function Invoke-In([string]$dir, [scriptblock]$block) { Push-Location (Join-Path $root $dir); try { & $block; if ($LASTEXITCODE) { exit $LASTEXITCODE } } finally { Pop-Location } }

switch ($Command) {
  'up'          { Invoke-In '.' { docker compose up -d } }
  'down'        { Invoke-In '.' { docker compose down } }
  'logs'        { Invoke-In '.' { docker compose logs -f } }
  'migrate'     { Invoke-In '.' { docker compose exec api sh -c 'dotnet tool restore && dotnet ef database update --project src/TroubleCouple.Infrastructure --startup-project src/TroubleCouple.Api' } }
  'test-server' { Invoke-In 'server' { dotnet test } }
  'test-web'    { Invoke-In 'web' { npm test } }
  'test'        { Invoke-In 'server' { dotnet test }; Invoke-In 'web' { npm test } }
  'lint'        { Invoke-In 'server' { dotnet format --verify-no-changes }; Invoke-In 'web' { npm run lint } }
  'e2e'         { Invoke-In 'web' { npx playwright test } }
}
