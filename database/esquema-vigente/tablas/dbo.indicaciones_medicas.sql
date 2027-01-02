-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.indicaciones_medicas (
    id UNIQUEIDENTIFIER NOT NULL,
    evento_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    texto NVARCHAR(2000) NOT NULL,
    fecha_prevista DATE NULL,
    criterio NVARCHAR(1000) NULL,
    informacion_adicional NVARCHAR(2000) NULL,
    emitida_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    emitida_en DATETIME2(3) NOT NULL,
    estado_codigo NVARCHAR(24) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_im_estado DEFAULT ('PENDIENTE_LECTURA'),
    revision INT NOT NULL CONSTRAINT DF_im_revision DEFAULT ((1)),
    leida_por_cuenta_id UNIQUEIDENTIFIER NULL,
    leida_en DATETIME2(3) NULL,
    resuelta_por_cuenta_id UNIQUEIDENTIFIER NULL,
    resuelta_en DATETIME2(3) NULL,
    incidencia NVARCHAR(2000) NULL,
    hora_prevista TIME(0) NULL,
    CONSTRAINT PK_im PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_im_emitida_por FOREIGN KEY (emitida_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_im_evento FOREIGN KEY (evento_id, residente_id, centro_id) REFERENCES dbo.eventos_asistenciales (id, residente_id, centro_id),
    CONSTRAINT FK_im_leida_por FOREIGN KEY (leida_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_im_resuelta_por FOREIGN KEY (resuelta_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_im_estado CHECK ([estado_codigo]='NO_REALIZADA' OR [estado_codigo]='REALIZADA' OR [estado_codigo]='LEIDA' OR [estado_codigo]='PENDIENTE_LECTURA'),
    CONSTRAINT CK_im_hora CHECK ([hora_prevista] IS NULL OR [fecha_prevista] IS NOT NULL),
    CONSTRAINT CK_im_lectura CHECK ([estado_codigo]='PENDIENTE_LECTURA' AND [leida_por_cuenta_id] IS NULL AND [leida_en] IS NULL OR [estado_codigo]<>'PENDIENTE_LECTURA' AND [leida_por_cuenta_id] IS NOT NULL AND [leida_en] IS NOT NULL),
    CONSTRAINT CK_im_plan CHECK ([fecha_prevista] IS NOT NULL OR len(ltrim(rtrim(isnull([criterio],''))))>(0)),
    CONSTRAINT CK_im_resolucion CHECK (([estado_codigo]='LEIDA' OR [estado_codigo]='PENDIENTE_LECTURA') AND [resuelta_por_cuenta_id] IS NULL AND [resuelta_en] IS NULL AND [incidencia] IS NULL OR [estado_codigo]='REALIZADA' AND [resuelta_por_cuenta_id] IS NOT NULL AND [resuelta_en] IS NOT NULL AND [incidencia] IS NULL OR [estado_codigo]='NO_REALIZADA' AND [resuelta_por_cuenta_id] IS NOT NULL AND [resuelta_en] IS NOT NULL AND len(ltrim(rtrim(isnull([incidencia],''))))>(0)),
    CONSTRAINT CK_im_texto CHECK (len(ltrim(rtrim([texto])))>(0))
);
GO
CREATE NONCLUSTERED INDEX IX_im_bandeja ON dbo.indicaciones_medicas (centro_id, estado_codigo, emitida_en);
CREATE NONCLUSTERED INDEX IX_im_evento ON dbo.indicaciones_medicas (evento_id);
CREATE UNIQUE NONCLUSTERED INDEX UX_im_episodio ON dbo.indicaciones_medicas (id, evento_id, residente_id, centro_id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.indicaciones_medicas AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.indicaciones_medicas AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.indicaciones_medicas;
GO

-- Igual que en 0106, más la vuelta a LEIDA al anular la marca del hospital con el episodio abierto.
CREATE TRIGGER dbo.TR_im_guard ON dbo.indicaciones_medicas AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM deleted d JOIN inserted i ON i.id = d.id
        WHERE i.evento_id <> d.evento_id OR i.residente_id <> d.residente_id OR i.centro_id <> d.centro_id
           OR i.texto <> d.texto OR ISNULL(i.fecha_prevista, '19000101') <> ISNULL(d.fecha_prevista, '19000101')
           OR (i.hora_prevista IS NULL AND d.hora_prevista IS NOT NULL) OR (i.hora_prevista IS NOT NULL AND d.hora_prevista IS NULL)
           OR i.hora_prevista <> d.hora_prevista
           OR ISNULL(i.criterio, N'') <> ISNULL(d.criterio, N'') OR ISNULL(i.informacion_adicional, N'') <> ISNULL(d.informacion_adicional, N'')
           OR i.emitida_por_cuenta_id <> d.emitida_por_cuenta_id OR i.emitida_en <> d.emitida_en
           OR i.revision <> d.revision + 1
           OR (d.leida_por_cuenta_id IS NOT NULL AND (i.leida_por_cuenta_id <> d.leida_por_cuenta_id OR i.leida_en <> d.leida_en))
           OR NOT ((d.estado_codigo = 'PENDIENTE_LECTURA' AND i.estado_codigo = 'LEIDA')
                   OR (d.estado_codigo = 'LEIDA' AND i.estado_codigo IN ('REALIZADA', 'NO_REALIZADA'))
                   OR (d.estado_codigo = 'REALIZADA' AND i.estado_codigo = 'LEIDA'
                       AND EXISTS (SELECT 1 FROM dbo.indicaciones_hospital a
                                     JOIN dbo.indicaciones_hospital m ON m.indicacion_id = a.indicacion_id AND m.numero = a.numero - 1
                                     JOIN dbo.eventos_asistenciales ea ON ea.id = a.evento_id
                                    WHERE a.indicacion_id = i.id AND a.accion_codigo = 'ANULACION' AND a.transaccion_id = CURRENT_TRANSACTION_ID()
                                      AND m.registrado_en = d.resuelta_en AND ea.estado_codigo <> 'CERRADO'))))
        THROW 50333, 'MEDICAL_INDICATION_TRANSITION_INVALID', 1;
END;
GO
CREATE TRIGGER dbo.TR_im_no_delete ON dbo.indicaciones_medicas INSTEAD OF DELETE AS
    THROW 50334, 'MEDICAL_INDICATION_DELETE_FORBIDDEN', 1;
GO

CREATE TRIGGER dbo.TR_im_suspension_guard ON dbo.indicaciones_medicas AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                ON s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL)
        THROW 50454, 'RESIDENT_SUSPENDED', 1;
END;
GO
