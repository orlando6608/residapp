-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.traslados_residente (
    id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    episodio_id UNIQUEIDENTIFIER NOT NULL,
    unidad_origen_id UNIQUEIDENTIFIER NOT NULL,
    unidad_destino_id UNIQUEIDENTIFIER NOT NULL,
    intervalo_origen_id UNIQUEIDENTIFIER NOT NULL,
    intervalo_destino_id UNIQUEIDENTIFIER NOT NULL,
    eventos_trasladados INT NOT NULL,
    borrador_basal_cancelado BIT NOT NULL,
    trasladado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    trasladado_por_perfil NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    trasladado_en DATETIME2(3) NOT NULL,
    transaccion_id BIGINT NOT NULL CONSTRAINT DF_trr_transaccion DEFAULT (current_transaction_id()),
    CONSTRAINT PK_trr PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_trr_by FOREIGN KEY (trasladado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_trr_destination FOREIGN KEY (centro_id, unidad_destino_id) REFERENCES dbo.unidades (centro_id, id),
    CONSTRAINT FK_trr_episode FOREIGN KEY (episodio_id, residente_id, centro_id) REFERENCES dbo.episodios_residente_centro (id, residente_id, centro_id),
    CONSTRAINT FK_trr_interval_destination FOREIGN KEY (intervalo_destino_id) REFERENCES dbo.intervalos_ubicacion_residente (id),
    CONSTRAINT FK_trr_interval_origin FOREIGN KEY (intervalo_origen_id) REFERENCES dbo.intervalos_ubicacion_residente (id),
    CONSTRAINT FK_trr_origin FOREIGN KEY (centro_id, unidad_origen_id) REFERENCES dbo.unidades (centro_id, id),
    CONSTRAINT FK_trr_resident FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT CK_trr_events CHECK ([eventos_trasladados]>=(0)),
    CONSTRAINT CK_trr_profile CHECK ([trasladado_por_perfil]='ENFERMERIA' OR [trasladado_por_perfil]='ADMINISTRACION')
);
GO
CREATE NONCLUSTERED INDEX IX_trr_resident ON dbo.traslados_residente (centro_id, residente_id, trasladado_en);
CREATE UNIQUE NONCLUSTERED INDEX UX_trr_scope ON dbo.traslados_residente (id, residente_id, centro_id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.traslados_residente AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.traslados_residente AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.traslados_residente;
GO
CREATE TRIGGER dbo.TR_trr_immutable ON dbo.traslados_residente INSTEAD OF UPDATE, DELETE AS
    THROW 50440, 'RESIDENT_TRANSFER_IMMUTABLE', 1;
GO
