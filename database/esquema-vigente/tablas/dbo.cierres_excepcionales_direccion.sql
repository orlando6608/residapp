-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.cierres_excepcionales_direccion (
    evento_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    motivo NVARCHAR(300) NOT NULL,
    indicaciones_abiertas INT NOT NULL,
    cerrado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    cerrado_en DATETIME2(3) NOT NULL,
    transaccion_id BIGINT NOT NULL CONSTRAINT DF_ced_transaccion DEFAULT (current_transaction_id()),
    CONSTRAINT PK_ced PRIMARY KEY CLUSTERED (evento_id),
    CONSTRAINT FK_ced_cuenta FOREIGN KEY (cerrado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_ced_evento FOREIGN KEY (evento_id, residente_id, centro_id) REFERENCES dbo.eventos_asistenciales (id, residente_id, centro_id),
    CONSTRAINT CK_ced_indicaciones CHECK ([indicaciones_abiertas]>(0)),
    CONSTRAINT CK_ced_motivo CHECK (len(ltrim(rtrim([motivo])))>(0))
);
GO
CREATE NONCLUSTERED INDEX IX_ced_residente ON dbo.cierres_excepcionales_direccion (centro_id, residente_id, cerrado_en);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.cierres_excepcionales_direccion AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.cierres_excepcionales_direccion AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.cierres_excepcionales_direccion;
GO

CREATE TRIGGER dbo.TR_ced_immutable ON dbo.cierres_excepcionales_direccion INSTEAD OF UPDATE, DELETE AS
    THROW 50560, 'EXCEPTIONAL_CLOSURE_IMMUTABLE', 1;
GO
