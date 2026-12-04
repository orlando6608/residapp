-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.protocolo_urgente_registros (
    id UNIQUEIDENTIFIER NOT NULL,
    protocolo_id UNIQUEIDENTIFIER NOT NULL,
    tipo_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    texto NVARCHAR(2000) NULL,
    servicio_contactado NVARCHAR(200) NULL,
    contactado_en DATETIME2(3) NULL,
    registrado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    registrado_en DATETIME2(3) NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    CONSTRAINT PK_pur PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_pur_protocolo FOREIGN KEY (centro_id, protocolo_id) REFERENCES dbo.protocolos_urgentes (centro_id, id),
    CONSTRAINT FK_pur_registrado_por FOREIGN KEY (registrado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_pur_contacto_no_futuro CHECK ([contactado_en] IS NULL OR [contactado_en]<=dateadd(minute,(5),[registrado_en])),
    CONSTRAINT CK_pur_tipo CHECK (([tipo_codigo]='EVOLUCION' OR [tipo_codigo]='ACTUACION') AND len(ltrim(rtrim(isnull([texto],''))))>(0) AND [servicio_contactado] IS NULL AND [contactado_en] IS NULL OR [tipo_codigo]='CONTACTO' AND len(ltrim(rtrim(isnull([servicio_contactado],''))))>(0) AND [contactado_en] IS NOT NULL AND ([texto] IS NULL OR len(ltrim(rtrim([texto])))>(0)))
);
GO
CREATE NONCLUSTERED INDEX IX_pur_protocolo ON dbo.protocolo_urgente_registros (protocolo_id, registrado_en);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.protocolo_urgente_registros AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.protocolo_urgente_registros AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.protocolo_urgente_registros;
GO

CREATE TRIGGER dbo.TR_pur_immutable ON dbo.protocolo_urgente_registros INSTEAD OF UPDATE, DELETE AS
    THROW 50351, 'URGENT_PROTOCOL_ENTRY_IMMUTABLE', 1;
GO
