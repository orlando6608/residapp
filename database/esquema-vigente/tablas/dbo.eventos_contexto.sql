-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.eventos_contexto (
    evento_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    version_basal_id UNIQUEIDENTIFIER NULL,
    intervalo_ubicacion_id UNIQUEIDENTIFIER NULL,
    capturado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_ectx PRIMARY KEY CLUSTERED (evento_id),
    CONSTRAINT FK_ectx_basal FOREIGN KEY (version_basal_id, residente_id, centro_id) REFERENCES dbo.basales_version (id, residente_id, centro_id),
    CONSTRAINT FK_ectx_evento FOREIGN KEY (evento_id, residente_id, centro_id) REFERENCES dbo.eventos_asistenciales (id, residente_id, centro_id),
    CONSTRAINT FK_ectx_ubicacion FOREIGN KEY (intervalo_ubicacion_id, residente_id, centro_id) REFERENCES dbo.intervalos_ubicacion_residente (id, residente_id, centro_id)
);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.eventos_contexto AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.eventos_contexto AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.eventos_contexto;
GO

CREATE TRIGGER dbo.TR_ectx_immutable ON dbo.eventos_contexto INSTEAD OF UPDATE, DELETE AS
    THROW 50370, 'CLINICAL_EVENT_CONTEXT_IMMUTABLE', 1;
GO
