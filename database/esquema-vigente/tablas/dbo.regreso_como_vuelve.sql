-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.regreso_como_vuelve (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    numero INT NOT NULL,
    medio_codigo NVARCHAR(24) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cambiado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    cambiado_por_perfil NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cambiado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_rcv PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_rcv_cuenta FOREIGN KEY (cambiado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_rcv_residente FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT CK_rcv_medio CHECK ([medio_codigo]=N'SOLO' OR [medio_codigo]=N'FAMILIA' OR [medio_codigo]=N'EMPRESA' OR [medio_codigo]=N'TRANSPORTE_CENTRO'),
    CONSTRAINT CK_rcv_numero CHECK ([numero]>=(1)),
    CONSTRAINT CK_rcv_perfil CHECK ([cambiado_por_perfil]='ENFERMERIA' OR [cambiado_por_perfil]='ADMINISTRACION')
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_rcv_numero ON dbo.regreso_como_vuelve (centro_id, residente_id, numero);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.regreso_como_vuelve AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.regreso_como_vuelve AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.regreso_como_vuelve;
GO
CREATE TRIGGER dbo.TR_rcv_immutable ON dbo.regreso_como_vuelve INSTEAD OF UPDATE, DELETE AS
    THROW 51225, 'REGRESO_IMMUTABLE', 1;
GO

-- Cómo vuelve: un centro con el servicio de Centro de Día, una persona activa y no suspendida que esté AHORA en una unidad de día (una etapa sin fin), y cada versión distinta de la anterior
-- salvo que la anterior sea de una etapa de día pasada (quien vuelve a la unidad de día no conserva lo de antes, y hay que poder guardarlo otra vez).
CREATE TRIGGER dbo.TR_rcv_reglas ON dbo.regreso_como_vuelve AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id
         WHERE c.codigo = N'PLATAFORMA'
            OR NOT EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = N'CENTRO_DE_DIA'))
        THROW 51217, 'REGRESO_CENTER_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.residentes r ON r.centro_id = i.centro_id AND r.id = i.residente_id
         WHERE r.estado <> N'ACTIVE'
            OR EXISTS (SELECT 1 FROM dbo.suspensiones_residente s WHERE s.residente_id = i.residente_id AND s.finalizada_en IS NULL))
        THROW 51218, 'REGRESO_RESIDENT_INVALID', 1;
    IF EXISTS (SELECT 1 FROM inserted i WHERE NOT EXISTS (SELECT 1 FROM dbo.fn_etapas_dia(i.centro_id, i.residente_id) e WHERE e.fin IS NULL))
        THROW 51219, 'REGRESO_NOT_IN_DAY_UNIT', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN dbo.zonas_vigentes_centros z ON z.centro_id = i.centro_id
          CROSS APPLY (SELECT e.inicio FROM dbo.fn_etapas_dia(i.centro_id, i.residente_id) e WHERE e.fin IS NULL) etapa
          LEFT JOIN dbo.regreso_como_vuelve previous WITH (FORCESEEK (UX_rcv_numero (centro_id, residente_id, numero)))
                 ON previous.centro_id = i.centro_id AND previous.residente_id = i.residente_id AND previous.numero = i.numero - 1
         WHERE i.numero > 1 AND (previous.id IS NULL
            OR (previous.medio_codigo = i.medio_codigo AND CAST(CAST(previous.cambiado_en AS DATETIMEOFFSET) AT TIME ZONE z.nombre_windows AS DATE) >= etapa.inicio)))
        THROW 51220, 'REGRESO_SEQUENCE_INVALID', 1;
END;
GO
