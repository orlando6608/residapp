-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.turnos_personal_centro (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    numero INT NOT NULL,
    activa BIT NOT NULL,
    confirma_informado BIT NOT NULL,
    cambiado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    cambiado_por_perfil NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cambiado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_tpc PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_tpc_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_tpc_cuenta FOREIGN KEY (cambiado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_tpc_confirmacion CHECK ([activa]=(0) OR [confirma_informado]=(1)),
    CONSTRAINT CK_tpc_numero CHECK ([numero]>=(1)),
    CONSTRAINT CK_tpc_perfil CHECK ([cambiado_por_perfil]='ADMINISTRACION')
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_tpc_numero ON dbo.turnos_personal_centro (centro_id, numero);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.turnos_personal_centro AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.turnos_personal_centro AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.turnos_personal_centro;
GO

CREATE TRIGGER dbo.TR_tpc_immutable ON dbo.turnos_personal_centro INSTEAD OF UPDATE, DELETE AS
    THROW 51261, 'STAFF_SCHEDULE_IMMUTABLE', 1;
GO

-- La primera fila es un encendido y cada una cambia el valor de la anterior.
CREATE TRIGGER dbo.TR_tpc_reglas ON dbo.turnos_personal_centro AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.turnos_personal_centro previous ON previous.centro_id = i.centro_id AND previous.numero = i.numero - 1
         WHERE (i.numero = 1 AND i.activa = 0)
            OR (i.numero > 1 AND (previous.id IS NULL OR previous.activa = i.activa)))
        THROW 51260, 'STAFF_SCHEDULE_SEQUENCE_INVALID', 1;
END;
GO
