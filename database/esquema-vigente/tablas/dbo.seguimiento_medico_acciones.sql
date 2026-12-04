-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.seguimiento_medico_acciones (
    id UNIQUEIDENTIFIER NOT NULL,
    seguimiento_id UNIQUEIDENTIFIER NOT NULL,
    tipo_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    texto NVARCHAR(2000) NULL,
    fecha_prevista DATE NULL,
    criterio NVARCHAR(1000) NULL,
    equipo_entrante NVARCHAR(100) NULL,
    transferencia_id UNIQUEIDENTIFIER NULL,
    registrado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    registrado_en DATETIME2(3) NOT NULL,
    equipo_entrante_id UNIQUEIDENTIFIER NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    hora_prevista TIME(0) NULL,
    CONSTRAINT PK_sma PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_sma_equipo_entrante FOREIGN KEY (equipo_entrante_id) REFERENCES dbo.equipos (id),
    CONSTRAINT FK_sma_registrado_por FOREIGN KEY (registrado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_sma_seguimiento FOREIGN KEY (centro_id, seguimiento_id) REFERENCES dbo.seguimientos_medicos (centro_id, id),
    CONSTRAINT FK_sma_transferencia FOREIGN KEY (centro_id, transferencia_id) REFERENCES dbo.seguimiento_medico_acciones (centro_id, id),
    CONSTRAINT CK_sma_equipo_entrante CHECK ([equipo_entrante_id] IS NULL OR [tipo_codigo]='TRANSFERENCIA'),
    CONSTRAINT CK_sma_hora CHECK ([hora_prevista] IS NULL OR [fecha_prevista] IS NOT NULL),
    CONSTRAINT CK_sma_tipo CHECK ([tipo_codigo]='ACTUACION' AND len(ltrim(rtrim(isnull([texto],''))))>(0) AND [fecha_prevista] IS NULL AND [criterio] IS NULL AND [equipo_entrante] IS NULL AND [transferencia_id] IS NULL OR [tipo_codigo]='REPROGRAMACION' AND len(ltrim(rtrim(isnull([texto],''))))>(0) AND ([fecha_prevista] IS NOT NULL OR len(ltrim(rtrim(isnull([criterio],''))))>(0)) AND [equipo_entrante] IS NULL AND [transferencia_id] IS NULL OR [tipo_codigo]='TRANSFERENCIA' AND len(ltrim(rtrim(isnull([equipo_entrante],''))))>(0) AND [fecha_prevista] IS NULL AND [criterio] IS NULL AND [transferencia_id] IS NULL OR [tipo_codigo]='CONSERVACION' AND [fecha_prevista] IS NULL AND [criterio] IS NULL AND [equipo_entrante] IS NULL AND [transferencia_id] IS NULL OR [tipo_codigo]='RECEPCION' AND [transferencia_id] IS NOT NULL AND [texto] IS NULL AND [fecha_prevista] IS NULL AND [criterio] IS NULL AND [equipo_entrante] IS NULL)
);
GO
CREATE NONCLUSTERED INDEX IX_sma_seguimiento ON dbo.seguimiento_medico_acciones (seguimiento_id, registrado_en);
CREATE UNIQUE NONCLUSTERED INDEX UX_sma_centro ON dbo.seguimiento_medico_acciones (centro_id, id);
CREATE UNIQUE NONCLUSTERED INDEX UX_sma_recepcion ON dbo.seguimiento_medico_acciones (transferencia_id) WHERE ([transferencia_id] IS NOT NULL);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.seguimiento_medico_acciones AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.seguimiento_medico_acciones AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.seguimiento_medico_acciones;
GO

CREATE TRIGGER dbo.TR_sma_immutable ON dbo.seguimiento_medico_acciones INSTEAD OF UPDATE, DELETE AS
    THROW 50341, 'MEDICAL_FOLLOW_UP_ACTION_IMMUTABLE', 1;
GO
