#requires -Version 5.1
<#
  read-hid-reports.ps1 - le os relatorios HID brutos do Magic Keyboard (PID 0x0321)
  durante um tempo fixo e mostra cada relatorio com um horario.

  Serve para descobrir qual codigo o teclado manda para F1/F2 (brilho), fn+F1 etc.
  Nao altera nada no sistema. Pode rodar sem administrador (se alguma colecao
  recusar, ela e tentada so para leitura).

  Uso:
    powershell -ExecutionPolicy Bypass -File tools\hid-probe\read-hid-reports.ps1
    ... -Seconds 30

  Durante a leitura, aparecem avisos "APERTE ..." no console. Aperte a tecla
  indicada uma vez, no momento do aviso.
#>
param([int]$Seconds = 30)
$log = Join-Path $env:TEMP "mackeymapper-hid-reports.log"
Start-Transcript -Path $log -Force | Out-Null

$ErrorActionPreference = 'Stop'

Add-Type -TypeDefinition @"
using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Threading;

public class HidReader
{
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr sa, uint disposition, uint flags, IntPtr tmpl);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool ReadFile(IntPtr h, byte[] buf, uint n, out uint read, IntPtr ov);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool CloseHandle(IntPtr h);

    public string Name;
    public string Path;
    public string Access;
    IntPtr handle;
    ConcurrentQueue<string> queue;
    volatile bool run;

    public static HidReader Open(string path, string name, ConcurrentQueue<string> q, out string error)
    {
        error = null;
        const uint RW = 0xC0000000, RO = 0x80000000;
        foreach (uint access in new[] { RW, RO })
        {
            IntPtr h = CreateFile(path, access, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (h != new IntPtr(-1))
            {
                var r = new HidReader { Name = name, Path = path, Access = access == RW ? "read/write" : "read-only", handle = h, queue = q, run = true };
                var t = new Thread(r.Loop) { IsBackground = true };
                t.Start();
                return r;
            }
            error = "CreateFile error " + Marshal.GetLastWin32Error();
        }
        return null;
    }

    void Loop()
    {
        var buf = new byte[256];
        while (run)
        {
            uint n;
            if (!ReadFile(handle, buf, (uint)buf.Length, out n, IntPtr.Zero) || n == 0)
            {
                if (!run) break;
                Thread.Sleep(20);
                continue;
            }
            var data = new byte[n];
            Array.Copy(buf, data, n);
            queue.Enqueue(DateTime.Now.ToString("HH:mm:ss.fff") + "  " + Name + "  len=" + n + "  " + BitConverter.ToString(data));
        }
    }

    public void Close()
    {
        run = false;
        CloseHandle(handle);
    }
}
"@

$guid = '{4d1e55b2-f16f-11cf-88cb-001111000030}'   # GUID de interface HID
$devices = Get-PnpDevice -PresentOnly -ErrorAction SilentlyContinue |
    Where-Object { $_.InstanceId -like 'HID\*' -and $_.InstanceId -match 'PID_0321|PID&0321' }

if (-not $devices) {
    Write-Host "Nenhum Magic Keyboard (PID 0x0321) conectado encontrado. Ligue o teclado pelo Bluetooth e tente de novo." -ForegroundColor Red
    exit 1
}

$queue = New-Object 'System.Collections.Concurrent.ConcurrentQueue[string]'
$readers = @()
foreach ($d in $devices) {
    $path = '\\?\' + ($d.InstanceId -replace '\\', '#') + '#' + $guid
    $err = $null
    $r = [HidReader]::Open($path, $d.InstanceId, $queue, [ref]$err)
    if ($r) {
        Write-Host ("Lendo: {0} ({1})" -f $d.InstanceId, $r.Access) -ForegroundColor Cyan
        $readers += $r
    } else {
        Write-Host ("Nao consegui abrir {0}: {1}" -f $d.InstanceId, $err) -ForegroundColor Yellow
    }
}
if (-not $readers) { Write-Host "Nenhuma colecao HID pode ser lida." -ForegroundColor Red; exit 2 }

# Roteiro de teclas: (segundo, texto)
$cues = @(
    @(4,  'APERTE F1 uma vez (brilho menos, sem fn)'),
    @(8,  'APERTE F2 uma vez (brilho mais, sem fn)'),
    @(12, 'APERTE fn + F1 uma vez'),
    @(16, 'APERTE fn + F2 uma vez'),
    @(20, 'APERTE o botao de bloqueio (Touch ID) uma vez'),
    @(24, 'APERTE a tecla de volume (F11/F12) uma vez')
)
$start = Get-Date
$nextCue = 0
Write-Host ("Gravando por {0} s. Comece agora." -f $Seconds) -ForegroundColor Green

while (((Get-Date) - $start).TotalSeconds -lt $Seconds) {
    while ($nextCue -lt $cues.Count -and ((Get-Date) - $start).TotalSeconds -ge $cues[$nextCue][0]) {
        Write-Host (">>> " + $cues[$nextCue][1]) -ForegroundColor Magenta
        try { [Console]::Beep(880, 150) } catch { }
        $nextCue++
    }
    $line = $null
    while ($queue.TryDequeue([ref]$line)) { Write-Host $line }
    Start-Sleep -Milliseconds 20
}
Start-Sleep -Milliseconds 300
$line = $null
while ($queue.TryDequeue([ref]$line)) { Write-Host $line }

# Sai direto: fechar os handles com a leitura ativa pode travar o processo.
Write-Host "Fim da leitura. Registro salvo em: $log" -ForegroundColor Green
[Environment]::Exit(0)
