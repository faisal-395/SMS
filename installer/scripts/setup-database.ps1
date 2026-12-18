<#
  SchoolMS installer helper: prepares PostgreSQL and writes the app's machine settings.
  Called by setup.iss (as administrator). Exit code 0 = OK; anything else = failure (message on stderr).

  - No PostgreSQL yet: installs the bundled PostgreSQL silently with a random superuser password, keeps it
    listening on localhost only, and saves that password in the restricted config folder for support.
  - PostgreSQL already installed: uses it, with the superuser password the person typed in the installer.
  - Creates the "schoolms" login (random password, CREATEDB so backup restore can swap databases) and the
    "schoolms" database, then writes config\appsettings.Local.json (admins and SYSTEM only).
  - Upgrade (config already there): nothing to do.
#>
param(
    [Parameter(Mandatory)] [string] $DataDir,          # C:\ProgramData\SchoolMS
    [string] $PgInstaller = '',                        # path to postgresql-16.x-windows-x64.exe (fresh PostgreSQL only)
    [string] $SuperPasswordFile = '',                  # existing PostgreSQL only: file holding the postgres password (deleted after use)
    [int] $PgPort = 5432,
    [int] $AppPort = 5080
)
$ErrorActionPreference = 'Stop'
$configDir = Join-Path $DataDir 'config'
$configFile = Join-Path $configDir 'appsettings.Local.json'
$log = Join-Path $DataDir 'logs\installer.log'
New-Item -ItemType Directory -Force (Join-Path $DataDir 'logs'), $configDir | Out-Null
function Log([string] $m) { Add-Content -Path $log -Value ("{0:yyyy-MM-dd HH:mm:ss} {1}" -f (Get-Date), $m) }

function New-Password([int] $length = 24) {
    $chars = 'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789'
    $bytes = New-Object byte[] $length
    [System.Security.Cryptography.RandomNumberGenerator]::Fill($bytes)
    -join ($bytes | ForEach-Object { $chars[$_ % $chars.Length] })
}

# Only Administrators and SYSTEM may read the folder that holds passwords.
function Protect-Folder([string] $path) {
    $acl = New-Object System.Security.AccessControl.DirectorySecurity
    $acl.SetAccessRuleProtection($true, $false)
    $inherit = [System.Security.AccessControl.InheritanceFlags]'ContainerInherit, ObjectInherit'
    foreach ($sid in 'S-1-5-32-544', 'S-1-5-18') {   # BUILTIN\Administrators, NT AUTHORITY\SYSTEM
        $id = New-Object System.Security.Principal.SecurityIdentifier $sid
        $acl.AddAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule $id, 'FullControl', $inherit, 'None', 'Allow'))
    }
    Set-Acl -Path $path -AclObject $acl
}

function Find-PostgresInstall {
    $key = 'HKLM:\SOFTWARE\PostgreSQL\Installations'
    if (-not (Test-Path $key)) { return $null }
    Get-ChildItem $key | ForEach-Object { Get-ItemProperty $_.PSPath } |
        Where-Object { $_.'Base Directory' -and (Test-Path (Join-Path $_.'Base Directory' 'bin\psql.exe')) } |
        Sort-Object { [version]($_.Version -replace '[^0-9.].*$', '') } -Descending |
        Select-Object -First 1
}

function Invoke-Psql([string] $bin, [string] $password, [string] $sql, [string] $db = 'postgres') {
    $env:PGPASSWORD = $password
    try {
        $out = & (Join-Path $bin 'psql.exe') -h localhost -p $PgPort -U postgres -d $db -v ON_ERROR_STOP=1 -tAc $sql 2>&1
        if ($LASTEXITCODE -ne 0) { throw "psql failed: $out" }
        return $out
    } finally { Remove-Item Env:\PGPASSWORD -ErrorAction SilentlyContinue }
}

$SuperPassword = ''
if ($SuperPasswordFile -and (Test-Path $SuperPasswordFile)) {
    $SuperPassword = (Get-Content $SuperPasswordFile -Raw).Trim()
    Remove-Item $SuperPasswordFile -Force
}

try {
    if (Test-Path $configFile) { Log 'Upgrade: existing settings kept.'; exit 0 }

    $pg = Find-PostgresInstall
    if (-not $pg) {
        if (-not $PgInstaller -or -not (Test-Path $PgInstaller)) { throw 'PostgreSQL is not installed and the PostgreSQL installer was not found.' }
        $SuperPassword = New-Password
        Log 'Installing PostgreSQL silently...'
        $pgArgs = @('--mode', 'unattended', '--unattendedmodeui', 'none', '--superpassword', $SuperPassword,
                  '--serverport', "$PgPort", '--disable-components', 'pgAdmin,stackbuilder', '--enable-components', 'server,commandlinetools')
        $p = Start-Process -FilePath $PgInstaller -ArgumentList $pgArgs -Wait -PassThru
        if ($p.ExitCode -ne 0) { throw "The PostgreSQL installer failed (exit code $($p.ExitCode))." }
        $pg = Find-PostgresInstall
        if (-not $pg) { throw 'PostgreSQL was installed but could not be found.' }
        Set-Content -Path (Join-Path $configDir 'postgres-superuser.txt') -Value $SuperPassword -Encoding ascii

        # Keep the database private to this PC: only the app (on the same machine) talks to it.
        $conf = Join-Path $pg.'Data Directory' 'postgresql.conf'
        $text = Get-Content $conf -Raw
        $text = [regex]::Replace($text, "(?m)^\s*#?\s*listen_addresses\s*=.*$", "listen_addresses = 'localhost'")
        Set-Content -Path $conf -Value $text -Encoding ascii
        $service = $pg.'Service ID'
        if ($service) { Restart-Service -Name $service -Force; Start-Sleep -Seconds 3 }
        Log "PostgreSQL $($pg.Version) installed; listening on localhost only."
    }
    elseif (-not $SuperPassword) {
        throw 'PostgreSQL is already installed: please enter its "postgres" password in the installer.'
    }

    $bin = Join-Path $pg.'Base Directory' 'bin'
    $appPassword = New-Password
    $roleExists = Invoke-Psql $bin $SuperPassword "SELECT 1 FROM pg_roles WHERE rolname = 'schoolms'"
    if ($roleExists -eq '1') {
        Invoke-Psql $bin $SuperPassword "ALTER ROLE schoolms WITH LOGIN CREATEDB PASSWORD '$appPassword'" | Out-Null
    } else {
        Invoke-Psql $bin $SuperPassword "CREATE ROLE schoolms WITH LOGIN CREATEDB PASSWORD '$appPassword'" | Out-Null
    }
    $dbExists = Invoke-Psql $bin $SuperPassword "SELECT 1 FROM pg_database WHERE datname = 'schoolms'"
    if ($dbExists -ne '1') { Invoke-Psql $bin $SuperPassword 'CREATE DATABASE schoolms OWNER schoolms' | Out-Null }
    Log 'Database "schoolms" and login "schoolms" are ready.'

    $settings = [ordered]@{
        ConnectionStrings = @{ Default = "Host=localhost;Port=$PgPort;Database=schoolms;Username=schoolms;Password=$appPassword" }
        Urls              = "http://0.0.0.0:$AppPort"
        Storage           = @{ DataRoot = $DataDir }
        Backup            = @{ PgBinPath = $bin }
    }
    $settings | ConvertTo-Json -Depth 4 | Set-Content -Path $configFile -Encoding utf8
    Protect-Folder $configDir
    Log "Settings written to $configFile"
    exit 0
}
catch {
    Log "ERROR: $($_.Exception.Message)"
    [Console]::Error.WriteLine($_.Exception.Message)
    exit 1
}
