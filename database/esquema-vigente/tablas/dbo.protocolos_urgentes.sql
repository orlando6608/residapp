-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.protocolos_urgentes (
    id UNIQUEIDENTIFIER NOT NULL,
    evento_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    perfil_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    nota_activacion NVARCHAR(2000) NULL,
    activado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    activado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_pu PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_pu_activado_por FOREIGN KEY (activado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_pu_evento FOREIGN KEY (evento_id, residente_id, centro_id) REFERENCES dbo.eventos_asistenciales (id, residente_id, centro_id),
    CONSTRAINT CK_pu_nota CHECK ([nota_activacion] IS NULL OR len(ltrim(rtrim([nota_activacion])))>(0)),
    CONSTRAINT CK_pu_perfil CHECK ([perfil_codigo]='MEDICINA' OR [perfil_codigo]='ENFERMERIA')
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_pu_centro ON dbo.protocolos_urgentes (centro_id, id);
CREATE UNIQUE NONCLUSTERED INDEX UX_pu_evento ON dbo.protocolos_urgentes (evento_id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.protocolos_urgentes AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.protocolos_urgentes AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.protocolos_urgentes;
GO

CREATE TRIGGER dbo.TR_pu_immutable ON dbo.protocolos_urgentes INSTEAD OF UPDATE, DELETE AS
    THROW 50350, 'URGENT_PROTOCOL_IMMUTABLE', 1;
GO
