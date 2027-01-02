-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.indicaciones_hospital (
    id UNIQUEIDENTIFIER NOT NULL,
    indicacion_id UNIQUEIDENTIFIER NOT NULL,
    numero INT NOT NULL,
    accion_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    fuente_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NULL,
    fecha_prueba DATE NULL,
    evento_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    perfil_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    registrado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    registrado_en DATETIME2(3) NOT NULL,
    transaccion_id BIGINT NOT NULL CONSTRAINT DF_ih_transaccion DEFAULT (current_transaction_id()),
    CONSTRAINT PK_ih PRIMARY KEY CLUSTERED (id),
    CONSTRAINT UQ_ih_cadena UNIQUE NONCLUSTERED (indicacion_id, numero),
    CONSTRAINT FK_ih_indicacion FOREIGN KEY (indicacion_id, evento_id, residente_id, centro_id) REFERENCES dbo.indicaciones_medicas (id, evento_id, residente_id, centro_id),
    CONSTRAINT FK_ih_informe FOREIGN KEY (evento_id) REFERENCES dbo.informes_derivacion (evento_id),
    CONSTRAINT FK_ih_registrado_por FOREIGN KEY (registrado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_ih_accion CHECK ([accion_codigo]='REGISTRO' AND [numero]%(2)=(1) AND [perfil_codigo]='ENFERMERIA' AND [fuente_codigo] IS NOT NULL AND ([fuente_codigo]='OTRA' OR [fuente_codigo]='LLAMADA_AL_HOSPITAL' OR [fuente_codigo]='INFORME_DEL_HOSPITAL') OR [accion_codigo]='ANULACION' AND [numero]%(2)=(0) AND [fuente_codigo] IS NULL AND [fecha_prueba] IS NULL),
    CONSTRAINT CK_ih_numero CHECK ([numero]>=(1)),
    CONSTRAINT CK_ih_perfil CHECK ([perfil_codigo]='MEDICINA' OR [perfil_codigo]='ENFERMERIA')
);
GO
CREATE NONCLUSTERED INDEX IX_ih_centro ON dbo.indicaciones_hospital (centro_id, residente_id);
CREATE NONCLUSTERED INDEX IX_ih_evento ON dbo.indicaciones_hospital (evento_id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.indicaciones_hospital AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.indicaciones_hospital AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.indicaciones_hospital;
GO

/* Registrar: con una vuelta vigente, el episodio abierto, la indicación emitida antes de firmar el informe y dada por hecha por esta misma marca (misma cuenta y misma
   hora). El día de la prueba va del de la derivación al de la llegada; la aplicación lo mira con la hora del centro y aquí se deja un día de margen, porque estas horas
   están en UTC. Anular: solo la marca que está vigente, y mientras siga siendo ella la que dio por hecha la indicación. */
CREATE TRIGGER dbo.TR_ih_guard ON dbo.indicaciones_hospital AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                ON s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL
               WHERE i.accion_codigo = 'REGISTRO')
        THROW 50454, 'RESIDENT_SUSPENDED', 1;

    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN dbo.indicaciones_medicas im ON im.id = i.indicacion_id
          JOIN dbo.eventos_asistenciales ea ON ea.id = i.evento_id
          JOIN dbo.informes_derivacion rd WITH (FORCESEEK) ON rd.evento_id = i.evento_id
         OUTER APPLY (SELECT TOP (1) vu.llegada_en FROM dbo.vueltas_urgencias vu
                       WHERE vu.evento_id = i.evento_id
                         AND NOT EXISTS (SELECT 1 FROM dbo.vueltas_urgencias x WHERE x.registro_id = vu.registro_id AND x.accion_codigo = 'ANULACION')
                       ORDER BY vu.numero DESC) live
         WHERE im.estado_codigo <> 'REALIZADA'
            OR (i.numero > 1 AND NOT EXISTS (SELECT 1 FROM dbo.indicaciones_hospital a WHERE a.indicacion_id = i.indicacion_id AND a.numero = i.numero - 1))
            OR (i.accion_codigo = 'REGISTRO'
                AND (ea.estado_codigo = 'CERRADO' OR live.llegada_en IS NULL OR im.emitida_en >= rd.firmado_en
                     OR im.resuelta_en <> i.registrado_en OR im.resuelta_por_cuenta_id <> i.registrado_por_cuenta_id
                     OR i.fecha_prueba < DATEADD(DAY, -1, CAST(rd.firmado_en AS DATE)) OR i.fecha_prueba > DATEADD(DAY, 1, CAST(live.llegada_en AS DATE))))
            OR (i.accion_codigo = 'ANULACION'
                AND NOT EXISTS (SELECT 1 FROM dbo.indicaciones_hospital m
                                 WHERE m.indicacion_id = i.indicacion_id AND m.numero = i.numero - 1 AND m.registrado_en = im.resuelta_en)))
        THROW 51290, 'HOSPITAL_MARK_NOT_APPLICABLE', 1;
END;
GO

CREATE TRIGGER dbo.TR_ih_immutable ON dbo.indicaciones_hospital INSTEAD OF UPDATE, DELETE AS
    THROW 51271, 'EMERGENCY_RETURN_IMMUTABLE', 1;
GO
