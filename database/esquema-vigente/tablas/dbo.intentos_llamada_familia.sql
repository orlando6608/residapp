-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.intentos_llamada_familia (
    id UNIQUEIDENTIFIER NOT NULL,
    informe_id UNIQUEIDENTIFIER NOT NULL,
    evento_id UNIQUEIDENTIFIER NOT NULL,
    contacto NVARCHAR(200) NOT NULL,
    llamado_en DATETIME2(3) NOT NULL,
    resultado_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    nota NVARCHAR(2000) NULL,
    registrado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    registrado_en DATETIME2(3) NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    CONSTRAINT PK_ilf PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_ilf_informe FOREIGN KEY (centro_id, informe_id) REFERENCES dbo.informes_derivacion (centro_id, id),
    CONSTRAINT FK_ilf_registrado_por FOREIGN KEY (registrado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_ilf_contacto CHECK (len(ltrim(rtrim([contacto])))>(0)),
    CONSTRAINT CK_ilf_no_futuro CHECK ([llamado_en]<=dateadd(minute,(5),[registrado_en])),
    CONSTRAINT CK_ilf_nota CHECK ([nota] IS NULL OR len(ltrim(rtrim([nota])))>(0)),
    CONSTRAINT CK_ilf_resultado CHECK ([resultado_codigo]='NUMERO_ERRONEO' OR [resultado_codigo]='NO_CONTESTA' OR [resultado_codigo]='CONTACTADO')
);
GO
CREATE NONCLUSTERED INDEX IX_ilf_evento ON dbo.intentos_llamada_familia (evento_id, registrado_en);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.intentos_llamada_familia AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.intentos_llamada_familia AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.intentos_llamada_familia;
GO

CREATE TRIGGER dbo.TR_ilf_immutable ON dbo.intentos_llamada_familia INSTEAD OF UPDATE, DELETE AS
    THROW 50361, 'FAMILY_CALL_ATTEMPT_IMMUTABLE', 1;
GO
