-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.turnos_del_dia_centro (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    numero INT NOT NULL,
    cambiado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    cambiado_por_perfil NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cambiado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_tdc PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_tdc_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_tdc_cuenta FOREIGN KEY (cambiado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_tdc_numero CHECK ([numero]>=(1)),
    CONSTRAINT CK_tdc_perfil CHECK ([cambiado_por_perfil]='ADMINISTRACION')
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_tdc_centro_id ON dbo.turnos_del_dia_centro (centro_id, id);
CREATE UNIQUE NONCLUSTERED INDEX UX_tdc_numero ON dbo.turnos_del_dia_centro (centro_id, numero);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.turnos_del_dia_centro AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.turnos_del_dia_centro AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.turnos_del_dia_centro;
GO

CREATE TRIGGER dbo.TR_tdc_immutable ON dbo.turnos_del_dia_centro INSTEAD OF UPDATE, DELETE AS
    THROW 51281, 'DAY_SHIFTS_IMMUTABLE', 1;
GO

-- Los números de un centro van seguidos: 1, 2, 3…
CREATE TRIGGER dbo.TR_tdc_reglas ON dbo.turnos_del_dia_centro AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE i.numero > 1
           AND NOT EXISTS (SELECT 1 FROM dbo.turnos_del_dia_centro previous WHERE previous.centro_id = i.centro_id AND previous.numero = i.numero - 1))
        THROW 51280, 'DAY_SHIFTS_SEQUENCE_INVALID', 1;
END;
GO
