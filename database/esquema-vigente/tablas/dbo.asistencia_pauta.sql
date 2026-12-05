-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.asistencia_pauta (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    numero INT NOT NULL,
    dias_esperados TINYINT NOT NULL,
    cambiado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    cambiado_por_perfil NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cambiado_en DATETIME2(3) NOT NULL,
    vigente_desde DATE NOT NULL CONSTRAINT DF_asp_vigente_desde DEFAULT ('00010101'),
    CONSTRAINT PK_asp PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_asp_cuenta FOREIGN KEY (cambiado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_asp_residente FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT CK_asp_dias CHECK ([dias_esperados]>=(1) AND [dias_esperados]<=(127)),
    CONSTRAINT CK_asp_numero CHECK ([numero]>=(1)),
    CONSTRAINT CK_asp_perfil CHECK ([cambiado_por_perfil]='ENFERMERIA' OR [cambiado_por_perfil]='ADMINISTRACION')
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_asp_numero ON dbo.asistencia_pauta (centro_id, residente_id, numero);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.asistencia_pauta AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.asistencia_pauta AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.asistencia_pauta;
GO
CREATE TRIGGER dbo.TR_asp_immutable ON dbo.asistencia_pauta INSTEAD OF UPDATE, DELETE AS
    THROW 51152, 'ASSISTANCE_IMMUTABLE', 1;
GO

-- Una pauta nueva exige que la persona esté AHORA en una unidad de Centro de Día (una etapa sin fin).
CREATE   TRIGGER dbo.TR_asp_reglas ON dbo.asistencia_pauta AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id
         WHERE c.codigo = N'PLATAFORMA'
            OR NOT EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = N'CENTRO_DE_DIA'))
        THROW 51150, 'ASSISTANCE_CENTER_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.residentes r ON r.centro_id = i.centro_id AND r.id = i.residente_id
         WHERE r.estado <> N'ACTIVE'
            OR EXISTS (SELECT 1 FROM dbo.suspensiones_residente s WHERE s.residente_id = i.residente_id AND s.finalizada_en IS NULL))
        THROW 51153, 'ASSISTANCE_RESIDENT_INVALID', 1;
    IF EXISTS (SELECT 1 FROM inserted i WHERE NOT EXISTS (SELECT 1 FROM dbo.fn_etapas_dia(i.centro_id, i.residente_id) e WHERE e.fin IS NULL))
        THROW 51158, 'ASSISTANCE_NOT_IN_DAY_UNIT', 1;
    -- Los mismos días que la anterior no son un cambio, salvo que la anterior sea de una etapa de día pasada: la de quien vuelve no vale y hay que poder guardarla otra vez (punto 17).
    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN dbo.zonas_vigentes_centros z ON z.centro_id = i.centro_id
          CROSS APPLY (SELECT e.inicio FROM dbo.fn_etapas_dia(i.centro_id, i.residente_id) e WHERE e.fin IS NULL) etapa
          LEFT JOIN dbo.asistencia_pauta previous WITH (FORCESEEK (UX_asp_numero (centro_id, residente_id, numero)))
                 ON previous.centro_id = i.centro_id AND previous.residente_id = i.residente_id AND previous.numero = i.numero - 1
         WHERE i.numero > 1 AND (previous.id IS NULL
            OR (previous.dias_esperados = i.dias_esperados AND CAST(CAST(previous.cambiado_en AS DATETIMEOFFSET) AT TIME ZONE z.nombre_windows AS DATE) >= etapa.inicio)))
        THROW 51151, 'ASSISTANCE_SEQUENCE_INVALID', 1;
    IF EXISTS (SELECT 1 FROM inserted i WHERE i.numero = 1 AND i.vigente_desde <> '00010101')
        THROW 51157, 'ASSISTANCE_PATTERN_DATE_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN dbo.zonas_vigentes_centros z ON z.centro_id = i.centro_id
          CROSS APPLY (SELECT CAST(CAST(SYSUTCDATETIME() AS DATETIMEOFFSET) AT TIME ZONE z.nombre_windows AS DATE) AS hoy) t
          OUTER APPLY (SELECT TOP (1) p.vigente_desde FROM dbo.asistencia_pauta p WITH (FORCESEEK (UX_asp_numero (centro_id, residente_id)))
                        WHERE p.centro_id = i.centro_id AND p.residente_id = i.residente_id AND p.numero < i.numero AND p.vigente_desde <= t.hoy
                        ORDER BY p.numero DESC) inforce
         WHERE i.numero > 1 AND (i.vigente_desde > DATEADD(DAY, 90, t.hoy) OR i.vigente_desde < ISNULL(inforce.vigente_desde, '00010101')))
        THROW 51157, 'ASSISTANCE_PATTERN_DATE_INVALID', 1;
END;
GO
