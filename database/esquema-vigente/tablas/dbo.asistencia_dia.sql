-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.asistencia_dia (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    fecha DATE NOT NULL,
    numero INT NOT NULL,
    estado_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    causa_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NULL,
    nota NVARCHAR(80) NULL,
    anotado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    anotado_por_perfil NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    anotado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_asd PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_asd_cuenta FOREIGN KEY (anotado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_asd_residente FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT CK_asd_causa CHECK ([estado_codigo]='ASISTIO' AND [causa_codigo] IS NULL OR [estado_codigo]='NO_ASISTIO' AND [causa_codigo] IS NOT NULL AND ([causa_codigo]='OTRO' OR [causa_codigo]='SIN_AVISO' OR [causa_codigo]='AVISO_FAMILIA')),
    CONSTRAINT CK_asd_estado CHECK ([estado_codigo]='NO_ASISTIO' OR [estado_codigo]='ASISTIO'),
    CONSTRAINT CK_asd_nota CHECK ([nota] IS NULL OR [causa_codigo]='OTRO' AND len(ltrim(rtrim([nota])))>(0) AND charindex(char((10)),[nota])=(0) AND charindex(char((13)),[nota])=(0)),
    CONSTRAINT CK_asd_numero CHECK ([numero]>=(1)),
    CONSTRAINT CK_asd_perfil CHECK ([anotado_por_perfil]='MEDICINA' OR [anotado_por_perfil]='ENFERMERIA' OR [anotado_por_perfil]='AUXILIAR' OR [anotado_por_perfil]='ADMINISTRACION' AND [numero]>(1) AND [nota] IS NULL)
);
GO
CREATE NONCLUSTERED INDEX IX_asd_fecha ON dbo.asistencia_dia (centro_id, fecha) INCLUDE (residente_id, numero, estado_codigo);
CREATE UNIQUE NONCLUSTERED INDEX UX_asd_numero ON dbo.asistencia_dia (centro_id, residente_id, fecha, numero);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.asistencia_dia AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.asistencia_dia AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.asistencia_dia;
GO
CREATE TRIGGER dbo.TR_asd_immutable ON dbo.asistencia_dia INSTEAD OF UPDATE, DELETE AS
    THROW 51152, 'ASSISTANCE_IMMUTABLE', 1;
GO

-- La marca de un día (también su rectificación) exige que la persona estuviera ese día en una unidad de Centro de Día. Se conserva «no anterior al día en que se creó la ficha» (condición 3a.3).
CREATE   TRIGGER dbo.TR_asd_reglas ON dbo.asistencia_dia AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id
         WHERE c.codigo = N'PLATAFORMA'
            OR (i.anotado_por_perfil <> N'ADMINISTRACION'
                AND NOT EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = N'CENTRO_DE_DIA')))
        THROW 51150, 'ASSISTANCE_CENTER_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.residentes r ON r.centro_id = i.centro_id AND r.id = i.residente_id
         WHERE i.anotado_por_perfil <> N'ADMINISTRACION'
           AND (r.estado <> N'ACTIVE'
                OR EXISTS (SELECT 1 FROM dbo.suspensiones_residente s WHERE s.residente_id = i.residente_id AND s.finalizada_en IS NULL)))
        THROW 51153, 'ASSISTANCE_RESIDENT_INVALID', 1;
    -- Administración solo corrige donde nadie más puede: con la persona activa, sin suspender y en un centro con el servicio, la marca la corrigen Auxiliar, Enfermería o Medicina, como siempre.
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.residentes r ON r.centro_id = i.centro_id AND r.id = i.residente_id
         WHERE i.anotado_por_perfil = N'ADMINISTRACION' AND r.estado = N'ACTIVE'
           AND NOT EXISTS (SELECT 1 FROM dbo.suspensiones_residente s WHERE s.residente_id = i.residente_id AND s.finalizada_en IS NULL)
           AND EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = N'CENTRO_DE_DIA'))
        THROW 51232, 'ASSISTANCE_RECTIFICATION_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN dbo.zonas_vigentes_centros z ON z.centro_id = i.centro_id
          JOIN dbo.residentes r ON r.centro_id = i.centro_id AND r.id = i.residente_id
         WHERE i.fecha > CAST(CAST(SYSUTCDATETIME() AS DATETIMEOFFSET) AT TIME ZONE z.nombre_windows AS DATE)
            OR i.fecha < CAST(CAST(r.creado_en AS DATETIMEOFFSET) AT TIME ZONE z.nombre_windows AS DATE))
        THROW 51154, 'ASSISTANCE_DATE_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE NOT EXISTS (SELECT 1 FROM dbo.fn_etapas_dia(i.centro_id, i.residente_id) e WHERE e.inicio <= i.fecha AND (e.fin IS NULL OR e.fin >= i.fecha)))
        THROW 51158, 'ASSISTANCE_NOT_IN_DAY_UNIT', 1;
    -- Una versión igual que la anterior no se admite, salvo el «Otro motivo» de Administración sobre el de otro perfil: rechazarla le diría que aquel no llevaba nota.
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.asistencia_dia previous WITH (FORCESEEK (UX_asd_numero (centro_id, residente_id, fecha, numero)))
                 ON previous.centro_id = i.centro_id AND previous.residente_id = i.residente_id AND previous.fecha = i.fecha AND previous.numero = i.numero - 1
         WHERE i.numero > 1 AND (previous.id IS NULL
            OR (previous.estado_codigo = i.estado_codigo AND ISNULL(previous.causa_codigo, N'') = ISNULL(i.causa_codigo, N'') AND ISNULL(previous.nota, N'') = ISNULL(i.nota, N'')
                AND NOT (i.anotado_por_perfil = N'ADMINISTRACION' AND previous.anotado_por_perfil <> N'ADMINISTRACION' AND ISNULL(i.causa_codigo, N'') = N'OTRO'))))
        THROW 51151, 'ASSISTANCE_SEQUENCE_INVALID', 1;
END;
GO
