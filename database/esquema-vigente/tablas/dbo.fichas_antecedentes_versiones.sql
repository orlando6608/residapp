-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.fichas_antecedentes_versiones (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    apartado_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    numero_version INT NOT NULL,
    estado_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    numero_elementos SMALLINT NOT NULL,
    fuente_codigo NVARCHAR(24) COLLATE Latin1_General_100_BIN2 NULL,
    motivo_codigo NVARCHAR(24) COLLATE Latin1_General_100_BIN2 NOT NULL,
    creado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    creado_por_perfil NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    creado_en DATETIME2(3) NOT NULL,
    transaccion_id BIGINT NOT NULL CONSTRAINT DF_fav_transaccion DEFAULT (current_transaction_id()),
    CONSTRAINT PK_fav PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_fav_cuenta FOREIGN KEY (creado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_fav_residente FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT CK_fav_apartado CHECK ([apartado_codigo]='MEDICACION' OR [apartado_codigo]='ENFERMEDADES' OR [apartado_codigo]='ALERGIAS'),
    CONSTRAINT CK_fav_elementos CHECK (([apartado_codigo]='ALERGIAS' AND ([numero_elementos]>=(0) AND [numero_elementos]<=(50)) OR [apartado_codigo]='ENFERMEDADES' AND ([numero_elementos]>=(0) AND [numero_elementos]<=(100)) OR [apartado_codigo]='MEDICACION' AND ([numero_elementos]>=(0) AND [numero_elementos]<=(60))) AND ([estado_codigo]<>'CON_ENTRADAS' OR [numero_elementos]>=(1)) AND ([apartado_codigo]='ALERGIAS' OR [estado_codigo]='CON_ENTRADAS' OR [numero_elementos]=(0))),
    CONSTRAINT CK_fav_estado CHECK ([estado_codigo]='NO_CONSTA' OR [estado_codigo]='NO_REFIERE' OR [estado_codigo]='CON_ENTRADAS'),
    CONSTRAINT CK_fav_fuente CHECK ([fuente_codigo] IS NULL OR ([fuente_codigo]='FAMILIA_CUIDADORES' OR [fuente_codigo]='RESIDENTE' OR [fuente_codigo]='RECETA_ELECTRONICA' OR [fuente_codigo]='INFORME_MEDICO')),
    CONSTRAINT CK_fav_motivo CHECK ([motivo_codigo]='CORRECCION' OR [motivo_codigo]='ACTUALIZACION' OR [motivo_codigo]='REGISTRO_INICIAL'),
    CONSTRAINT CK_fav_motivo_inicial CHECK ([numero_version]=(1) AND [motivo_codigo]='REGISTRO_INICIAL' OR [numero_version]>(1) AND [motivo_codigo]<>'REGISTRO_INICIAL'),
    CONSTRAINT CK_fav_numero CHECK ([numero_version]>=(1)),
    CONSTRAINT CK_fav_perfil CHECK ([creado_por_perfil]='MEDICINA' OR [creado_por_perfil]='ENFERMERIA')
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_fav_scope ON dbo.fichas_antecedentes_versiones (id, residente_id, centro_id);
CREATE UNIQUE NONCLUSTERED INDEX UX_fav_version ON dbo.fichas_antecedentes_versiones (residente_id, apartado_codigo, numero_version);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.fichas_antecedentes_versiones AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.fichas_antecedentes_versiones AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.fichas_antecedentes_versiones;
GO

CREATE TRIGGER dbo.TR_fav_immutable ON dbo.fichas_antecedentes_versiones INSTEAD OF UPDATE, DELETE AS
    THROW 50920, 'HEALTH_BACKGROUND_IMMUTABLE', 1;
GO
