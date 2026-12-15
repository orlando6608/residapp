-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.zonas_centro (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    numero INT NOT NULL,
    zona_codigo NVARCHAR(40) COLLATE Latin1_General_100_BIN2 NOT NULL,
    motivo_codigo NVARCHAR(24) COLLATE Latin1_General_100_BIN2 NOT NULL,
    franjas_afectadas INT NOT NULL,
    citas_afectadas INT NOT NULL,
    cambiado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    cambiado_por_perfil NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cambiado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_zonas_centro PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_zc_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_zc_cuenta FOREIGN KEY (cambiado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_zc_zona FOREIGN KEY (zona_codigo) REFERENCES dbo.zonas_horarias (codigo),
    CONSTRAINT CK_zc_alta CHECK ([numero]=(1) AND [motivo_codigo]='ALTA' AND [franjas_afectadas]=(0) AND [citas_afectadas]=(0) OR [numero]>(1) AND [motivo_codigo]<>'ALTA'),
    CONSTRAINT CK_zc_motivo CHECK ([motivo_codigo]='CAMBIO_DE_UBICACION' OR [motivo_codigo]='ERROR_DE_ALTA' OR [motivo_codigo]='ALTA'),
    CONSTRAINT CK_zc_numero CHECK ([numero]>=(1)),
    CONSTRAINT CK_zc_perfil CHECK ([cambiado_por_perfil]='PLATAFORMA'),
    CONSTRAINT CK_zc_recuentos CHECK ([franjas_afectadas]>=(0) AND [citas_afectadas]>=(0))
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_zc_numero ON dbo.zonas_centro (centro_id, numero);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.zonas_centro AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_estructura_escribe]([centro_id],[cambiado_por_cuenta_id],[cambiado_por_perfil])) ON dbo.zonas_centro AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_o_plataforma]([centro_id])) ON dbo.zonas_centro;
GO

CREATE TRIGGER dbo.TR_zc_immutable ON dbo.zonas_centro INSTEAD OF UPDATE, DELETE AS
    THROW 50991, 'CENTER_TIMEZONE_IMMUTABLE', 1;
GO

/* El centro reservado de Plataforma usa siempre Madrid y no tiene fila; cada fila sigue a la anterior y una corrección cambia de verdad de zona. */
CREATE TRIGGER dbo.TR_zc_valid ON dbo.zonas_centro AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id WHERE c.codigo = 'PLATAFORMA')
        THROW 50992, 'CENTER_TIMEZONE_CENTER_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.zonas_centro previous WITH (FORCESEEK (UX_zc_numero (centro_id, numero))) ON previous.centro_id = i.centro_id AND previous.numero = i.numero - 1
         WHERE i.numero > 1 AND (previous.id IS NULL OR previous.zona_codigo = i.zona_codigo))
        THROW 50993, 'CENTER_TIMEZONE_SEQUENCE_INVALID', 1;
END;
GO
