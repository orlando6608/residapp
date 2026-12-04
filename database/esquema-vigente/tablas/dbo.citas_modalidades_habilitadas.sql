-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.citas_modalidades_habilitadas (
    centro_id UNIQUEIDENTIFIER NOT NULL,
    equipo_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    modalidad_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_citas_modalidades PRIMARY KEY CLUSTERED (centro_id, equipo_codigo, modalidad_codigo),
    CONSTRAINT FK_citas_modalidades_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT CK_citas_modalidades_equipo CHECK ([equipo_codigo]='ENFERMERIA' OR [equipo_codigo]='MEDICO'),
    CONSTRAINT CK_citas_modalidades_modalidad CHECK ([modalidad_codigo]='VIDEOCONFERENCIA' OR [modalidad_codigo]='TELEFONICA' OR [modalidad_codigo]='PRESENCIAL')
);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_modalidades_habilitadas AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_modalidades_habilitadas AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_modalidades_habilitadas;
GO
