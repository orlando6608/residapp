-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.latidos_tareas (
    tarea NVARCHAR(40) COLLATE Latin1_General_100_BIN2 NOT NULL,
    estado NVARCHAR(20) COLLATE Latin1_General_100_BIN2 NOT NULL,
    ultima_vuelta_en DATETIME2(0) NOT NULL,
    ultima_correcta_en DATETIME2(0) NULL,
    duracion_ms INT NULL,
    tipo_excepcion NVARCHAR(100) COLLATE Latin1_General_100_BIN2 NULL,
    ultima_correcta_franja_en DATETIME2(0) NULL,
    CONSTRAINT PK_latidos_tareas PRIMARY KEY CLUSTERED (tarea),
    CONSTRAINT CK_latidos_tareas_correcta CHECK ([estado]<>N'CORRECTA' OR [ultima_correcta_en] IS NOT NULL),
    CONSTRAINT CK_latidos_tareas_duracion CHECK ([duracion_ms] IS NULL OR [duracion_ms]>=(0)),
    CONSTRAINT CK_latidos_tareas_estado CHECK ([estado]=N'SIN_IDENTIDAD' OR [estado]=N'APAGADA' OR [estado]=N'ERROR' OR [estado]=N'CORRECTA'),
    CONSTRAINT CK_latidos_tareas_franja CHECK ([ultima_correcta_franja_en] IS NULL OR ([tarea]=N'AVISO_CITA_EXTERNA' OR [tarea]=N'RECORDATORIO_CITA')),
    CONSTRAINT CK_latidos_tareas_tarea CHECK ([tarea]=N'CIERRE_SESIONES' OR [tarea]=N'AVISO_NOTAS_CJ' OR [tarea]=N'AVISO_RESPUESTAS_CJ' OR [tarea]=N'PURGA_CODIGOS_ACCESO' OR [tarea]=N'PURGA_ENVIOS_CORREO' OR [tarea]=N'CIERRE_AVISOS_SIN_RESOLVER' OR [tarea]=N'AVISO_CITA_EXTERNA' OR [tarea]=N'RECORDATORIO_CITA' OR [tarea]=N'AVISO_CAMBIO_CITA'),
    CONSTRAINT CK_latidos_tareas_tipo CHECK ([estado]=N'ERROR' AND [tipo_excepcion] IS NOT NULL OR [estado]<>N'ERROR' AND [tipo_excepcion] IS NULL),
    CONSTRAINT CK_latidos_tareas_tipo_caracteres CHECK ([tipo_excepcion] IS NULL OR [tipo_excepcion]=N'(omitido)' OR len([tipo_excepcion])>=(1) AND len([tipo_excepcion])<=(100) AND NOT ([tipo_excepcion]) collate Latin1_General_BIN2 like N'%[^A-Za-z0-9_.]%')
);
GO
