# Gestor atomico y persistente de recepcion de entregas multi-agente (Handoff Ledger)
# Protege la consulta, reserva y escritura del HandoffId frente a accesos concurrentes
# Si el archivo historico esta corrupto, bloquea sin sobrescribirlo para permitir recuperacion segura

class PersistentHandoffLedger {
    [string]$FilePath
    [string]$LockFilePath
    [int]$MaxLockRetries = 100
    [int]$RetryDelayMs = 50

    PersistentHandoffLedger([string]$Path) {
        if (-not $Path) {
            throw "El path del ledger no puede ser nulo o vacio."
        }
        $this.FilePath = [System.IO.Path]::GetFullPath($Path)
        $this.LockFilePath = $this.FilePath + ".lock"

        $dir = [System.IO.Path]::GetDirectoryName($this.FilePath)
        if ($dir -and -not (Test-Path -LiteralPath $dir)) {
            [System.IO.Directory]::CreateDirectory($dir) | Out-Null
        }
    }

    [System.Collections.Generic.List[psobject]] ReadLedgerEntries() {
        $list = [System.Collections.Generic.List[psobject]]::new()
        if (Test-Path -LiteralPath $this.FilePath) {
            $raw = [System.IO.File]::ReadAllText($this.FilePath, [System.Text.Encoding]::UTF8)
            if ([string]::IsNullOrWhiteSpace($raw)) {
                throw "Handoff blocked: Ledger file '$($this.FilePath)' is corrupted or empty."
            }
            try {
                $items = $raw | ConvertFrom-Json -ErrorAction Stop
                if ($null -ne $items) {
                    if ($items -is [System.Collections.IEnumerable] -and -not ($items -is [string])) {
                        foreach ($it in $items) { $list.Add($it) }
                    } else {
                        $list.Add($items)
                    }
                }
            } catch {
                throw "Handoff blocked: Ledger file '$($this.FilePath)' is corrupted: $($_.Exception.Message)"
            }
        }
        return $list
    }

    [psobject] ReceiveHandoff([string]$HandoffId, [string]$SourceChannel, [string]$PayloadHash) {
        if ([string]::IsNullOrWhiteSpace($HandoffId)) {
            throw "HandoffId no puede ser nulo o vacio."
        }

        $lockStream = $null
        $acquired = $false
        for ($i = 0; $i -lt $this.MaxLockRetries; $i++) {
            try {
                $lockStream = [System.IO.FileStream]::new(
                    $this.LockFilePath,
                    [System.IO.FileMode]::OpenOrCreate,
                    [System.IO.FileAccess]::ReadWrite,
                    [System.IO.FileShare]::None
                )
                $acquired = $true
                break
            } catch [System.IO.IOException] {
                Start-Sleep -Milliseconds $this.RetryDelayMs
            }
        }

        if (-not $acquired -or $null -eq $lockStream) {
            throw "Handoff blocked: No se pudo adquirir el bloqueo exclusivo sobre '$($this.LockFilePath)'."
        }

        try {
            $entries = $this.ReadLedgerEntries()
            $alreadyApplied = @($entries | Where-Object { $_.HandoffId -eq $HandoffId -and $_.ActionApplied -eq $true })

            if ($alreadyApplied.Count -gt 0) {
                $duplicateEntry = [ordered]@{
                    HandoffId     = $HandoffId
                    SourceChannel = $SourceChannel
                    PayloadHash   = $PayloadHash
                    Status        = 'REJECTED_DUPLICATE'
                    ActionApplied = $false
                    Message       = "Handoff ID '$HandoffId' already applied; duplicate rejected idempotently."
                    Timestamp     = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss')
                }
                $entries.Add([pscustomobject]$duplicateEntry)
                [System.IO.File]::WriteAllText($this.FilePath, ($entries | ConvertTo-Json -Depth 5), [System.Text.Encoding]::UTF8)
                return [pscustomobject]$duplicateEntry
            }

            $newEntry = [ordered]@{
                HandoffId     = $HandoffId
                SourceChannel = $SourceChannel
                PayloadHash   = $PayloadHash
                Status        = 'ACCEPTED_AND_APPLIED'
                ActionApplied = $true
                Message       = "Handoff ID '$HandoffId' accepted and recorded cleanly."
                Timestamp     = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss')
            }
            $entries.Add([pscustomobject]$newEntry)
            [System.IO.File]::WriteAllText($this.FilePath, ($entries | ConvertTo-Json -Depth 5), [System.Text.Encoding]::UTF8)
            return [pscustomobject]$newEntry
        }
        finally {
            if ($lockStream) {
                $lockStream.Dispose()
            }
        }
    }
}
