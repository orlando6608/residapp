-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.tipos_servicio_centro (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    numero INT NOT NULL,
    tipo_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    motivo_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cambiado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    cambiado_por_perfil NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cambiado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_tipos_servicio_centro PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_tsc_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_tsc_cuenta FOREIGN KEY (cambiado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_tsc_alta CHECK ([motivo_codigo]<>N'ALTA' OR [numero]=(1)),
    CONSTRAINT CK_tsc_motivo CHECK ([motivo_codigo]=N'ERROR_DE_ALTA' OR [motivo_codigo]=N'ALTA'),
    CONSTRAINT CK_tsc_numero CHECK ([numero]>=(1)),
    CONSTRAINT CK_tsc_perfil CHECK ([cambiado_por_perfil]=N'PLATAFORMA'),
    CONSTRAINT CK_tsc_tipo CHECK ([tipo_codigo]=N'CENTRO_DE_DIA' OR [tipo_codigo]=N'RESIDENCIA')
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_tsc_numero ON dbo.tipos_servicio_centro (centro_id, numero);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.tipos_servicio_centro AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_estructura_escribe]([centro_id],[cambiado_por_cuenta_id],[cambiado_por_perfil])) ON dbo.tipos_servicio_centro AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_o_plataforma]([centro_id])) ON dbo.tipos_servicio_centro;
GO

CREATE TRIGGER dbo.TR_tsc_immutable ON dbo.tipos_servicio_centro INSTEAD OF UPDATE, DELETE AS
    THROW 51132, 'CENTER_SERVICE_TYPE_HISTORY_IMMUTABLE', 1;
GO

/* El centro reservado de Plataforma no es un servicio y no tiene fila. El alta coincide con el tipo del centro (que ya existe con ese valor); cada corrección sigue a la anterior y cambia de
   verdad el tipo (respecto de la fila anterior o, si no hay, de RESIDENCIA: el de un centro anterior a este script). Una corrección solo la inserta quien tiene permisos de dueño, es decir, el
   procedimiento de abajo: la aplicación inserta el alta (lo necesita al crear el centro) pero no puede dejar a mano una fila de corrección sin que la columna cambie. */
CREATE TRIGGER dbo.TR_tsc_valid ON dbo.tipos_servicio_centro AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id WHERE c.codigo = N'PLATAFORMA')
        THROW 51131, 'CENTER_SERVICE_TYPE_CENTER_INVALID', 1;
    IF IS_MEMBER(N'db_owner') = 0 AND EXISTS (SELECT 1 FROM inserted WHERE motivo_codigo = N'ERROR_DE_ALTA')
        THROW 51133, 'CENTER_SERVICE_TYPE_SEQUENCE_INVALID', 1;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id WHERE i.motivo_codigo = N'ALTA' AND c.tipo_de_servicio <> i.tipo_codigo)
        THROW 51133, 'CENTER_SERVICE_TYPE_SEQUENCE_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.tipos_servicio_centro previous ON previous.centro_id = i.centro_id AND previous.numero = i.numero - 1
         WHERE i.motivo_codigo = N'ERROR_DE_ALTA'
           AND ((i.numero > 1 AND previous.id IS NULL) OR ISNULL(previous.tipo_codigo, N'RESIDENCIA') = i.tipo_codigo))
        THROW 51133, 'CENTER_SERVICE_TYPE_SEQUENCE_INVALID', 1;
END;
GO
