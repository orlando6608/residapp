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
CREATE TRIGGER dbo.TR_tsc_cerrada ON dbo.tipos_servicio_centro AFTER INSERT AS
    THROW 51191, 'CENTER_SERVICE_TYPE_HISTORY_CLOSED', 1;
GO

CREATE TRIGGER dbo.TR_tsc_immutable ON dbo.tipos_servicio_centro INSTEAD OF UPDATE, DELETE AS
    THROW 51132, 'CENTER_SERVICE_TYPE_HISTORY_IMMUTABLE', 1;
GO
