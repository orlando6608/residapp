-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.vinculaciones_cuenta_unidades (
    vinculacion_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    unidad_id UNIQUEIDENTIFIER NOT NULL,
    CONSTRAINT PK_vinculaciones_cuenta_unidades PRIMARY KEY CLUSTERED (vinculacion_id, unidad_id),
    CONSTRAINT FK_vinculaciones_unidades_unidad FOREIGN KEY (centro_id, unidad_id) REFERENCES dbo.unidades (centro_id, id),
    CONSTRAINT FK_vinculaciones_unidades_vinculacion FOREIGN KEY (vinculacion_id) REFERENCES dbo.vinculaciones_cuenta (id)
);
GO

CREATE TRIGGER dbo.TR_vinculaciones_cuenta_unidades_no_change ON dbo.vinculaciones_cuenta_unidades INSTEAD OF UPDATE, DELETE AS
    THROW 50542, 'ACCOUNT_LINK_DELETE_FORBIDDEN', 1;
GO
