# Developer commands for Windows. Usage: ./dev.ps1 up | down | logs | migrate | test | test-server | test-web | lint | e2e
# Production stack (docs/deploy.md): ./dev.ps1 prod-up | prod-down | backup | restore <yyyy-mm-dd> | restore-test
param(
  [Parameter(Mandatory = $true)][ValidateSet('up', 'down', 'logs', 'migrate', 'test', 'test-server', 'test-web', 'lint', 'e2e', 'prod-up', 'prod-down', 'backup', 'restore', 'restore-test')][string]$Command,
  [string]$Date
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

$prod = @('compose', '-f', 'docker-compose.prod.yml', '--env-file', '.env.production')

# Windows PowerShell 5.1 turns a native command's stderr (docker progress output) into an error under 'Stop', so native
# commands run with 'Continue' and the exit code decides.
function Invoke-In([string]$dir, [scriptblock]$block) {
  Push-Location (Join-Path $root $dir)
  $ErrorActionPreference = 'Continue'
  try { & $block; if ($LASTEXITCODE) { exit $LASTEXITCODE } } finally { Pop-Location }
}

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
  'prod-up'      { Invoke-In '.' { docker @prod up -d --build } }
  'prod-down'    { Invoke-In '.' { docker @prod down } }
  'backup'       { Invoke-In '.' { docker @prod run --rm ops /scripts/backup.sh once } }
  'restore'      {
    if (-not $Date) { Write-Error 'Usage: ./dev.ps1 restore yyyy-mm-dd' }
    Invoke-In '.' { docker @prod stop api; docker @prod run --rm ops /scripts/restore.sh $Date; $failed = $LASTEXITCODE; docker @prod start api; if ($failed) { exit $failed } }
  }
  'restore-test' { Invoke-In '.' { docker @prod run --rm ops /scripts/restore-test.sh } }
}
