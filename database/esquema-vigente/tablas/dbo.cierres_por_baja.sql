-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.cierres_por_baja (
    evento_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    aviso_baja_id UNIQUEIDENTIFIER NOT NULL,
    motivo NVARCHAR(300) NOT NULL,
    perfil_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cerrado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    cerrado_en DATETIME2(3) NOT NULL,
    transaccion_id BIGINT NOT NULL CONSTRAINT DF_cpb_transaccion DEFAULT (current_transaction_id()),
    CONSTRAINT PK_cpb PRIMARY KEY CLUSTERED (evento_id),
    CONSTRAINT FK_cpb_aviso FOREIGN KEY (aviso_baja_id, residente_id, centro_id) REFERENCES dbo.avisos_baja (id, residente_id, centro_id),
    CONSTRAINT FK_cpb_cuenta FOREIGN KEY (cerrado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_cpb_evento FOREIGN KEY (evento_id, residente_id, centro_id) REFERENCES dbo.eventos_asistenciales (id, residente_id, centro_id),
    CONSTRAINT CK_cpb_motivo CHECK (len(ltrim(rtrim([motivo])))>(0)),
    CONSTRAINT CK_cpb_perfil CHECK ([perfil_codigo]='MEDICINA' OR [perfil_codigo]='ENFERMERIA')
);
GO
CREATE NONCLUSTERED INDEX IX_cpb_aviso ON dbo.cierres_por_baja (aviso_baja_id);
CREATE NONCLUSTERED INDEX IX_cpb_residente ON dbo.cierres_por_baja (centro_id, residente_id, cerrado_en);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.cierres_por_baja AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.cierres_por_baja AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.cierres_por_baja;
GO

CREATE TRIGGER dbo.TR_cpb_immutable ON dbo.cierres_por_baja INSTEAD OF UPDATE, DELETE AS
    THROW 51231, 'DISCHARGE_CLOSURE_IMMUTABLE', 1;
GO
