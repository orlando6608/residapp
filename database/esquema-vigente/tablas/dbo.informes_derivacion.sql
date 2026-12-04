-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.informes_derivacion (
    id UNIQUEIDENTIFIER NOT NULL,
    evento_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    perfil_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    motivo NVARCHAR(2000) NOT NULL,
    informacion_adicional NVARCHAR(4000) NULL,
    contenido_json NVARCHAR(MAX) NOT NULL,
    huella_contenido CHAR(64) COLLATE Latin1_General_100_BIN2 NOT NULL,
    pdf VARBINARY(MAX) NOT NULL,
    huella_pdf CHAR(64) COLLATE Latin1_General_100_BIN2 NOT NULL,
    firmado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    firmado_en DATETIME2(3) NOT NULL,
    comunicaciones NVARCHAR(4000) NULL,
    CONSTRAINT PK_id PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_id_evento FOREIGN KEY (evento_id, residente_id, centro_id) REFERENCES dbo.eventos_asistenciales (id, residente_id, centro_id),
    CONSTRAINT FK_id_firmado_por FOREIGN KEY (firmado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_id_comunicaciones CHECK ([comunicaciones] IS NULL OR len(ltrim(rtrim([comunicaciones])))>(0)),
    CONSTRAINT CK_id_contenido CHECK (isjson([contenido_json])=(1)),
    CONSTRAINT CK_id_informacion CHECK ([informacion_adicional] IS NULL OR len(ltrim(rtrim([informacion_adicional])))>(0)),
    CONSTRAINT CK_id_motivo CHECK (len(ltrim(rtrim([motivo])))>(0)),
    CONSTRAINT CK_id_pdf CHECK (datalength([pdf])>(0)),
    CONSTRAINT CK_id_perfil CHECK ([perfil_codigo]='MEDICINA' OR [perfil_codigo]='ENFERMERIA')
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_id_centro ON dbo.informes_derivacion (centro_id, id);
CREATE UNIQUE NONCLUSTERED INDEX UX_id_evento ON dbo.informes_derivacion (evento_id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.informes_derivacion AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.informes_derivacion AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.informes_derivacion;
GO

CREATE TRIGGER dbo.TR_id_immutable ON dbo.informes_derivacion INSTEAD OF UPDATE, DELETE AS
    THROW 50360, 'REFERRAL_REPORT_IMMUTABLE', 1;
GO
