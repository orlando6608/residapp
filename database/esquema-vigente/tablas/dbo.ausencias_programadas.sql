-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.ausencias_programadas (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    tipo_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    ausencia_id UNIQUEIDENTIFIER NOT NULL,
    desde DATE NULL,
    hasta DATE NULL,
    motivo_codigo NVARCHAR(24) COLLATE Latin1_General_100_BIN2 NULL,
    causa_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NULL,
    registrado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    registrado_por_perfil NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    registrado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_aup PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_aup_ausencia FOREIGN KEY (ausencia_id) REFERENCES dbo.ausencias_programadas (id),
    CONSTRAINT FK_aup_cuenta FOREIGN KEY (registrado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_aup_residente FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT CK_aup_causa CHECK ([causa_codigo] IS NULL OR ([causa_codigo]='REGRESO_ANTES' OR [causa_codigo]='ERROR')),
    CONSTRAINT CK_aup_forma CHECK ([tipo_codigo]='REGISTRADA' AND [ausencia_id]=[id] AND [desde] IS NOT NULL AND [hasta] IS NOT NULL AND [hasta]>=[desde] AND (datediff(day,[desde],[hasta])+(1))<=(90) AND [motivo_codigo] IS NOT NULL AND [causa_codigo] IS NULL OR [tipo_codigo]='ANULADA' AND [ausencia_id]<>[id] AND [desde] IS NULL AND [hasta] IS NULL AND [motivo_codigo] IS NULL AND [causa_codigo]='ERROR' OR [tipo_codigo]='ACORTADA' AND [ausencia_id]<>[id] AND [desde] IS NULL AND [hasta] IS NOT NULL AND [motivo_codigo] IS NULL AND [causa_codigo]='REGRESO_ANTES'),
    CONSTRAINT CK_aup_motivo CHECK ([motivo_codigo] IS NULL OR ([motivo_codigo]='OTRO' OR [motivo_codigo]='VACACIONES' OR [motivo_codigo]='INGRESO_HOSPITALARIO')),
    CONSTRAINT CK_aup_perfil CHECK ([registrado_por_perfil]='ENFERMERIA' OR [registrado_por_perfil]='ADMINISTRACION'),
    CONSTRAINT CK_aup_tipo CHECK ([tipo_codigo]='ACORTADA' OR [tipo_codigo]='ANULADA' OR [tipo_codigo]='REGISTRADA')
);
GO
CREATE NONCLUSTERED INDEX IX_aup_residente ON dbo.ausencias_programadas (centro_id, residente_id, ausencia_id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.ausencias_programadas AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.ausencias_programadas AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.ausencias_programadas;
GO
CREATE TRIGGER dbo.TR_aup_immutable ON dbo.ausencias_programadas INSTEAD OF UPDATE, DELETE AS
    THROW 51152, 'ASSISTANCE_IMMUTABLE', 1;
GO

-- Una ausencia nueva exige que la persona esté AHORA en una unidad de Centro de Día y no empieza antes de su etapa de día actual; anularla o acortarla, no (ADR 0020, punto 14: rectificar sigue
-- siendo posible tras el traslado). Como la pauta, la de una etapa anterior no vale en la actual (Orlando, 2026-12-05): no choca con una nueva. Desde el 0141, Administración puede anularla o
-- acortarla también con la persona de baja o suspendida, o sin el servicio.
CREATE   TRIGGER dbo.TR_aup_reglas ON dbo.ausencias_programadas AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id
         WHERE c.codigo = N'PLATAFORMA'
            OR (NOT (i.registrado_por_perfil = N'ADMINISTRACION' AND i.tipo_codigo IN (N'ANULADA', N'ACORTADA'))
                AND NOT EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = N'CENTRO_DE_DIA')))
        THROW 51150, 'ASSISTANCE_CENTER_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.residentes r ON r.centro_id = i.centro_id AND r.id = i.residente_id
         WHERE NOT (i.registrado_por_perfil = N'ADMINISTRACION' AND i.tipo_codigo IN (N'ANULADA', N'ACORTADA'))
           AND (r.estado <> N'ACTIVE'
                OR EXISTS (SELECT 1 FROM dbo.suspensiones_residente s WHERE s.residente_id = i.residente_id AND s.finalizada_en IS NULL)))
        THROW 51153, 'ASSISTANCE_RESIDENT_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE i.tipo_codigo = N'REGISTRADA' AND NOT EXISTS (SELECT 1 FROM dbo.fn_etapas_dia(i.centro_id, i.residente_id) e WHERE e.fin IS NULL))
        THROW 51158, 'ASSISTANCE_NOT_IN_DAY_UNIT', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE i.tipo_codigo = N'REGISTRADA' AND EXISTS (SELECT 1 FROM dbo.fn_etapas_dia(i.centro_id, i.residente_id) e WHERE e.fin IS NULL AND i.desde < e.inicio))
        THROW 51215, 'ASSISTANCE_ABSENCE_BEFORE_STAGE', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.ausencias_programadas base WITH (FORCESEEK (IX_aup_residente (centro_id, residente_id, ausencia_id)))
                 ON base.centro_id = i.centro_id AND base.residente_id = i.residente_id AND base.ausencia_id = i.ausencia_id
                AND base.id = i.ausencia_id AND base.tipo_codigo = N'REGISTRADA'
         WHERE i.tipo_codigo IN (N'ANULADA', N'ACORTADA')
           AND (base.id IS NULL
                OR EXISTS (SELECT 1 FROM dbo.ausencias_programadas anulada WITH (FORCESEEK (IX_aup_residente (centro_id, residente_id, ausencia_id)))
                            WHERE anulada.centro_id = i.centro_id AND anulada.residente_id = i.residente_id AND anulada.ausencia_id = base.id
                              AND anulada.tipo_codigo = N'ANULADA' AND anulada.id <> i.id)))
        THROW 51155, 'ASSISTANCE_ABSENCE_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN dbo.ausencias_programadas base WITH (FORCESEEK (IX_aup_residente (centro_id, residente_id, ausencia_id)))
            ON base.centro_id = i.centro_id AND base.residente_id = i.residente_id AND base.ausencia_id = i.ausencia_id AND base.id = i.ausencia_id
         WHERE i.tipo_codigo = N'ACORTADA'
           AND (i.hasta < base.desde
                OR i.hasta >= (SELECT MIN(x.hasta) FROM dbo.ausencias_programadas x WITH (FORCESEEK (IX_aup_residente (centro_id, residente_id, ausencia_id)))
                                WHERE x.centro_id = i.centro_id AND x.residente_id = i.residente_id AND x.ausencia_id = base.id
                                  AND x.tipo_codigo IN (N'REGISTRADA', N'ACORTADA') AND x.id <> i.id)))
        THROW 51155, 'ASSISTANCE_ABSENCE_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN dbo.zonas_vigentes_centros z ON z.centro_id = i.centro_id
          CROSS APPLY (SELECT e.inicio FROM dbo.fn_etapas_dia(i.centro_id, i.residente_id) e WHERE e.fin IS NULL) etapa
          JOIN dbo.ausencias_programadas other WITH (FORCESEEK (IX_aup_residente (centro_id, residente_id)))
            ON other.centro_id = i.centro_id AND other.residente_id = i.residente_id AND other.tipo_codigo = N'REGISTRADA' AND other.id <> i.id
         WHERE i.tipo_codigo = N'REGISTRADA'
           AND CAST(CAST(other.registrado_en AS DATETIMEOFFSET) AT TIME ZONE z.nombre_windows AS DATE) >= etapa.inicio
           AND NOT EXISTS (SELECT 1 FROM dbo.ausencias_programadas anulada WITH (FORCESEEK (IX_aup_residente (centro_id, residente_id, ausencia_id)))
                            WHERE anulada.centro_id = i.centro_id AND anulada.residente_id = i.residente_id AND anulada.ausencia_id = other.id
                              AND anulada.tipo_codigo = N'ANULADA')
           AND other.desde <= i.hasta
           AND (SELECT MIN(x.hasta) FROM dbo.ausencias_programadas x WITH (FORCESEEK (IX_aup_residente (centro_id, residente_id, ausencia_id)))
                 WHERE x.centro_id = i.centro_id AND x.residente_id = i.residente_id AND x.ausencia_id = other.id
                   AND x.tipo_codigo IN (N'REGISTRADA', N'ACORTADA')) >= i.desde)
        THROW 51156, 'ASSISTANCE_ABSENCE_OVERLAP', 1;
END;
GO
