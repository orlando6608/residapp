<#
.SYNOPSIS
    Baja (o borra) las respuestas de la entrevista «Cuéntanos cómo es tu turno» del servidor de desarrollo. Lo ejecuta Orlando, nunca una sesión de IA.

.DESCRIPTION
    Las respuestas viven en el servidor, no en el repositorio (público). Ver docs/entrevista-turno/README.md.
    - Bajar (por defecto): si la persona ya pulsó «Listo para Orlando», deja una copia en privado-local\entrevista-turno\respuestas\ (ignorada por git)
      y dice hasta cuándo se puede conservar. Si sigue siendo un borrador, el servidor no da lo escrito: solo cuándo cambió por última vez.
    - Borrar: borra lo escrito en el servidor al cerrar la entrevista (pide escribir BORRAR para confirmarlo). Queda solo la anotación sin contenido.
    Las respuestas no pasan por ninguna herramienta de IA (decisión de Orlando del 2026-12-14): no se abren en una sesión de Claude, ChatGPT ni similares.

    Entra con la clave de lectura de Orlando (EntrevistaTurno:ClaveOrlando en la Web App), distinta de la de la persona que contesta. La toma, por este orden,
    de -Clave, de la variable de entorno RESIDAPP_CLAVE_ENTREVISTA_ORLANDO, del fichero ~\.residapp\clave-entrevista-orlando.txt o, si no hay nada, la pide por teclado.

    Crear el fichero (una vez, en PowerShell; la clave se teclea sin mostrarse):
        New-Item -ItemType Directory -Force "$HOME\.residapp" | Out-Null
        Read-Host 'Clave de lectura de la entrevista' -MaskInput | Set-Content "$HOME\.residapp\clave-entrevista-orlando.txt" -NoNewline

.EXAMPLE
    .\tools\entrevista-turno.ps1
    .\tools\entrevista-turno.ps1 -Accion Borrar
    .\tools\entrevista-turno.ps1 -Url http://localhost:5203
#>
param(
    [ValidateSet('Bajar', 'Borrar')] [string] $Accion = 'Bajar',
    [string] $Url = 'https://dev.residapp.es',
    [string] $Carpeta = (Join-Path $PSScriptRoot '..\privado-local\entrevista-turno\respuestas'),
    [string] $Clave = $env:RESIDAPP_CLAVE_ENTREVISTA_ORLANDO
)

$ErrorActionPreference = 'Stop'
$Url = $Url.TrimEnd('/')
$utf8 = New-Object System.Text.UTF8Encoding $false

if (-not $Clave) {
    $fichero = Join-Path $HOME '.residapp\clave-entrevista-orlando.txt'
    if (Test-Path $fichero) { $contenido = Get-Content $fichero -Raw; if ($contenido) { $Clave = $contenido.Trim() } }
}
if (-not $Clave) {
    if (-not [Environment]::UserInteractive -or [Console]::IsInputRedirected) {
        throw 'No hay clave: crea ~\.residapp\clave-entrevista-orlando.txt (ver la ayuda del script) o define RESIDAPP_CLAVE_ENTREVISTA_ORLANDO.'
    }
    $segura = Read-Host 'Clave de lectura de la entrevista' -AsSecureString
    $Clave = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($segura))
}

$cabeceras = @{ 'X-Clave-Orlando' = $Clave }
$api = "$Url/entrevista-turno/api/lectura"

function Fecha([string] $iso) { if ($iso) { ([DateTimeOffset]::Parse($iso)).ToLocalTime().ToString('dd/MM/yyyy HH:mm') } else { '-' } }

try {
    if ($Accion -eq 'Borrar') {
        $confirmacion = Read-Host 'Se borrará en el servidor todo lo escrito. Escribe BORRAR para confirmarlo'
        if ($confirmacion -cne 'BORRAR') { Write-Host 'No se ha borrado nada.'; return }
        $null = Invoke-WebRequest $api -Method Delete -Headers $cabeceras -UseBasicParsing
        Write-Host 'Borrado en el servidor. Borra también tu copia local y las fichas (lista de copias en docs\entrevista-turno\README.md).'
        return
    }

    $r = Invoke-WebRequest $api -Headers $cabeceras -UseBasicParsing
    if ($r.StatusCode -eq 204) { Write-Host 'No hay nada guardado en el servidor.'; return }
    $datos = $r.Content | ConvertFrom-Json
    if (-not $datos.listo) {
        Write-Host ('Sigue siendo un borrador: no se baja. Último cambio: {0}. Si pasan 30 días sin cambios, bórralo con -Accion Borrar.' -f (Fecha $datos.ultimoCambio))
        return
    }

    New-Item -ItemType Directory -Force $Carpeta | Out-Null
    $destino = Join-Path $Carpeta ('turno-{0}.json' -f (Get-Date -Format 'yyyyMMdd-HHmm'))
    [IO.File]::WriteAllText($destino, $r.Content, $utf8)
    $limite = ([DateTimeOffset]::Parse($datos.listo)).ToLocalTime().AddMonths(3).ToString('dd/MM/yyyy')
    Write-Host ('Listo desde el {0}; último cambio el {1}.' -f (Fecha $datos.listo), (Fecha $datos.ultimoCambio))
    Write-Host "Copia en $((Resolve-Path $destino).Path)"
    Write-Host "Se puede conservar hasta el $limite; después, borra el servidor (-Accion Borrar) y tus copias en los 7 días siguientes."
}
catch {
    $estado = $_.Exception.Response.StatusCode.value__
    if ($estado -eq 401) { throw 'La clave de lectura no es correcta (o no está configurada en el servidor).' }
    throw
}
