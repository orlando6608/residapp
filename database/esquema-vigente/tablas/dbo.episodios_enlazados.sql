-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.episodios_enlazados (
    evento_id UNIQUEIDENTIFIER NOT NULL,
    evento_anterior_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    perfil_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    registrado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    registrado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_ee PRIMARY KEY CLUSTERED (evento_id),
    CONSTRAINT FK_ee_anterior FOREIGN KEY (evento_anterior_id, residente_id, centro_id) REFERENCES dbo.eventos_asistenciales (id, residente_id, centro_id),
    CONSTRAINT FK_ee_evento FOREIGN KEY (evento_id, residente_id, centro_id) REFERENCES dbo.eventos_asistenciales (id, residente_id, centro_id),
    CONSTRAINT FK_ee_informe FOREIGN KEY (evento_anterior_id) REFERENCES dbo.informes_derivacion (evento_id),
    CONSTRAINT FK_ee_registrado_por FOREIGN KEY (registrado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_ee_distintos CHECK ([evento_id]<>[evento_anterior_id]),
    CONSTRAINT CK_ee_perfil CHECK ([perfil_codigo]='MEDICINA' OR [perfil_codigo]='ENFERMERIA')
);
GO
CREATE NONCLUSTERED INDEX IX_ee_anterior ON dbo.episodios_enlazados (evento_anterior_id);
CREATE NONCLUSTERED INDEX IX_ee_centro ON dbo.episodios_enlazados (centro_id, residente_id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.episodios_enlazados AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.episodios_enlazados AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.episodios_enlazados;
GO

/* El enlace nace con el episodio nuevo, desde uno que tiene una vuelta vigente. */
CREATE TRIGGER dbo.TR_ee_guard ON dbo.episodios_enlazados AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                ON s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL)
        THROW 50454, 'RESIDENT_SUSPENDED', 1;

    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.eventos_asistenciales ea ON ea.id = i.evento_id
         WHERE ea.recibido_en <> i.registrado_en
            OR NOT EXISTS (SELECT 1 FROM dbo.vueltas_urgencias vu
                            WHERE vu.evento_id = i.evento_anterior_id AND vu.accion_codigo = 'REGISTRO'
                              AND NOT EXISTS (SELECT 1 FROM dbo.vueltas_urgencias x WHERE x.registro_id = vu.id AND x.accion_codigo = 'ANULACION')))
        THROW 51291, 'LINKED_EVENT_NOT_APPLICABLE', 1;
END;
GO
CREATE TRIGGER dbo.TR_ee_immutable ON dbo.episodios_enlazados INSTEAD OF UPDATE, DELETE AS
    THROW 51271, 'EMERGENCY_RETURN_IMMUTABLE', 1;
GO
