-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.eventos_asistenciales (
    id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    unidad_id UNIQUEIDENTIFIER NOT NULL,
    origen_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cierre_id UNIQUEIDENTIFIER NULL,
    evento_clinico_id UNIQUEIDENTIFIER NULL,
    clasificacion_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    recibido_en DATETIME2(3) NOT NULL,
    estado_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_ea_estado DEFAULT ('PENDIENTE'),
    revision INT NOT NULL CONSTRAINT DF_ea_revision DEFAULT ((1)),
    valoracion_iniciada_por_cuenta_id UNIQUEIDENTIFIER NULL,
    valoracion_iniciada_en DATETIME2(3) NULL,
    cerrado_por_cuenta_id UNIQUEIDENTIFIER NULL,
    cerrado_en DATETIME2(3) NULL,
    comunicacion_familiar_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NULL,
    valoracion_medica_iniciada_por_cuenta_id UNIQUEIDENTIFIER NULL,
    valoracion_medica_iniciada_en DATETIME2(3) NULL,
    evento_clinico_perfil AS ((CONVERT([nvarchar](32),case [origen_codigo] when 'EVENTO_ENFERMERIA' then 'ENFERMERIA' when 'EVENTO_MEDICINA' then 'MEDICINA'  end)) collate Latin1_General_100_BIN2) PERSISTED,
    cierre_sistema_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT PK_ea PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_ea_cerrado_por FOREIGN KEY (cerrado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_ea_cierre FOREIGN KEY (cierre_id) REFERENCES dbo.cierres_cotidianos_residente (id),
    CONSTRAINT FK_ea_evento_clinico FOREIGN KEY (evento_clinico_id) REFERENCES dbo.eventos_clinicos (id),
    CONSTRAINT FK_ea_evento_clinico_perfil FOREIGN KEY (evento_clinico_id, evento_clinico_perfil) REFERENCES dbo.eventos_clinicos (id, registrado_por_perfil),
    CONSTRAINT FK_ea_iniciada_por FOREIGN KEY (valoracion_iniciada_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_ea_medica_iniciada_por FOREIGN KEY (valoracion_medica_iniciada_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_ea_resident FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT FK_ea_unit FOREIGN KEY (centro_id, unidad_id) REFERENCES dbo.unidades (centro_id, id),
    CONSTRAINT CK_ea_cierre CHECK ([estado_codigo]='CERRADO' AND [cerrado_por_cuenta_id] IS NOT NULL AND [cerrado_en] IS NOT NULL AND [comunicacion_familiar_codigo] IS NOT NULL OR [estado_codigo]<>'CERRADO' AND [cerrado_por_cuenta_id] IS NULL AND [cerrado_en] IS NULL AND [comunicacion_familiar_codigo] IS NULL),
    CONSTRAINT CK_ea_cierre_sistema CHECK ([cierre_sistema_codigo] IS NULL OR ([cierre_sistema_codigo]='SUSPENSION' OR [cierre_sistema_codigo]='POR_BAJA' OR [cierre_sistema_codigo]='DIRECCION_EXCEPCIONAL' OR [cierre_sistema_codigo]='FALLECIMIENTO') AND [estado_codigo]='CERRADO'),
    CONSTRAINT CK_ea_clasificacion CHECK ([clasificacion_codigo]='PRIORITARIO' OR [clasificacion_codigo]='ORDINARIO'),
    CONSTRAINT CK_ea_comunicacion CHECK ([comunicacion_familiar_codigo] IS NULL OR ([comunicacion_familiar_codigo]='PREPARAR' OR [comunicacion_familiar_codigo]='NO_COMUNICAR')),
    CONSTRAINT CK_ea_estado CHECK ([estado_codigo]='CERRADO' OR [estado_codigo]='PROTOCOLO_URGENTE_MEDICO' OR [estado_codigo]='PROTOCOLO_URGENTE' OR [estado_codigo]='EN_SEGUIMIENTO_MEDICO' OR [estado_codigo]='CON_INDICACION_PENDIENTE' OR [estado_codigo]='EN_VALORACION_MEDICA' OR [estado_codigo]='ESCALADO_MEDICINA' OR [estado_codigo]='EN_SEGUIMIENTO' OR [estado_codigo]='EN_VALORACION' OR [estado_codigo]='PENDIENTE'),
    CONSTRAINT CK_ea_inicio CHECK ([origen_codigo]='EVENTO_MEDICINA' AND [valoracion_iniciada_por_cuenta_id] IS NULL AND [valoracion_iniciada_en] IS NULL AND ([estado_codigo]='CERRADO' OR [estado_codigo]='PROTOCOLO_URGENTE_MEDICO' OR [estado_codigo]='EN_SEGUIMIENTO_MEDICO' OR [estado_codigo]='CON_INDICACION_PENDIENTE' OR [estado_codigo]='EN_VALORACION_MEDICA') OR [origen_codigo]<>'EVENTO_MEDICINA' AND ([estado_codigo]='PENDIENTE' AND [valoracion_iniciada_por_cuenta_id] IS NULL AND [valoracion_iniciada_en] IS NULL OR [estado_codigo]<>'PENDIENTE' AND [valoracion_iniciada_por_cuenta_id] IS NOT NULL AND [valoracion_iniciada_en] IS NOT NULL OR [estado_codigo]='CERRADO' AND [cierre_sistema_codigo] IS NOT NULL)),
    CONSTRAINT CK_ea_inicio_medico CHECK (NOT ([estado_codigo]='PROTOCOLO_URGENTE_MEDICO' OR [estado_codigo]='EN_SEGUIMIENTO_MEDICO' OR [estado_codigo]='CON_INDICACION_PENDIENTE' OR [estado_codigo]='EN_VALORACION_MEDICA') OR [valoracion_medica_iniciada_por_cuenta_id] IS NOT NULL AND [valoracion_medica_iniciada_en] IS NOT NULL),
    CONSTRAINT CK_ea_origen CHECK ([origen_codigo]='CAMBIO_AUXILIAR' AND [cierre_id]=[id] AND [evento_clinico_id] IS NULL OR ([origen_codigo]='EVENTO_MEDICINA' OR [origen_codigo]='EVENTO_ENFERMERIA') AND [evento_clinico_id]=[id] AND [cierre_id] IS NULL),
    CONSTRAINT CK_ea_revision CHECK ([revision]>=(1))
);
GO
CREATE NONCLUSTERED INDEX IX_ea_bandeja ON dbo.eventos_asistenciales (centro_id, unidad_id, clasificacion_codigo, estado_codigo, recibido_en);
CREATE NONCLUSTERED INDEX IX_ea_residente ON dbo.eventos_asistenciales (centro_id, residente_id, estado_codigo);
CREATE UNIQUE NONCLUSTERED INDEX UX_ea_scope ON dbo.eventos_asistenciales (id, residente_id, centro_id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.eventos_asistenciales AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.eventos_asistenciales AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.eventos_asistenciales;
GO
CREATE TRIGGER dbo.TR_ea_no_delete ON dbo.eventos_asistenciales INSTEAD OF DELETE AS
    THROW 50311, 'CLINICAL_EVENT_DELETE_FORBIDDEN', 1;
GO

/* Mismas reglas que en 0056: toda acción sobre un evento avanza su revisión y se frena aquí mientras haya una suspensión abierta; mover la unidad del evento por
   un traslado no cambia nada clínico y se deja pasar. Desde aquí también el cierre que hace la propia suspensión, en su transacción (las demás condiciones de ese
   cierre las comprueba TR_ea_transition_guard). Con ISNULL en las dos comparaciones: una escritura que no cierra no lleva código de cierre y las suspensiones de
   antes de 0142 no tienen transacción, y comparar con NULL dejaría pasar la escritura en vez de pararla. */
CREATE TRIGGER dbo.TR_ea_suspension_guard ON dbo.eventos_asistenciales AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN deleted d ON d.id = i.id
                JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                  ON s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL
                WHERE i.unidad_id = d.unidad_id
                  AND NOT (ISNULL(i.cierre_sistema_codigo, '') = 'SUSPENSION' AND d.cierre_sistema_codigo IS NULL
                           AND ISNULL(s.transaccion_id, -1) = CURRENT_TRANSACTION_ID()))
        THROW 50454, 'RESIDENT_SUSPENDED', 1;
END;
GO

-- Mismas reglas que en 0142, más la vuelta de Urgencias y su anulación.
CREATE TRIGGER dbo.TR_ea_transition_guard ON dbo.eventos_asistenciales AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM deleted d JOIN inserted i ON i.id = d.id
        CROSS APPLY (SELECT CASE WHEN i.estado_codigo = 'CERRADO' AND d.estado_codigo <> 'CERRADO'
                                      AND ((i.cierre_sistema_codigo = 'FALLECIMIENTO'
                                            AND EXISTS (SELECT 1 FROM dbo.bajas_residente b
                                                         WHERE b.residente_id = i.residente_id AND b.centro_id = i.centro_id
                                                           AND b.motivo_codigo = 'FALLECIMIENTO' AND b.transaccion_id = CURRENT_TRANSACTION_ID()))
                                           OR (i.cierre_sistema_codigo = 'DIRECCION_EXCEPCIONAL'
                                               AND EXISTS (SELECT 1 FROM dbo.cierres_excepcionales_direccion c WITH (FORCESEEK)
                                                            WHERE c.evento_id = i.id AND c.transaccion_id = CURRENT_TRANSACTION_ID())
                                               AND EXISTS (SELECT 1 FROM dbo.indicaciones_medicas im WITH (FORCESEEK)
                                                            WHERE im.evento_id = i.id AND im.estado_codigo IN ('PENDIENTE_LECTURA', 'LEIDA'))
                                               AND NOT EXISTS (SELECT 1 FROM dbo.protocolos_urgentes pu WITH (FORCESEEK) WHERE pu.evento_id = i.id)
                                               AND NOT EXISTS (SELECT 1 FROM dbo.informes_derivacion rd WITH (FORCESEEK) WHERE rd.evento_id = i.id))
                                           OR (i.cierre_sistema_codigo = 'POR_BAJA'
                                               AND EXISTS (SELECT 1 FROM dbo.cierres_por_baja c WITH (FORCESEEK)
                                                             JOIN dbo.avisos_baja a ON a.id = c.aviso_baja_id
                                                            WHERE c.evento_id = i.id AND c.transaccion_id = CURRENT_TRANSACTION_ID()
                                                              AND c.cerrado_por_cuenta_id = i.cerrado_por_cuenta_id
                                                              AND a.retirado_en IS NULL AND a.terminado_por_baja_id IS NULL
                                                              AND a.avisado_en > DATEADD(DAY, -30, SYSUTCDATETIME()))
                                               AND NOT EXISTS (SELECT 1 FROM dbo.informes_derivacion rd WITH (FORCESEEK) WHERE rd.evento_id = i.id))
                                           OR (i.cierre_sistema_codigo = 'SUSPENSION'
                                               AND d.estado_codigo NOT IN ('PROTOCOLO_URGENTE', 'PROTOCOLO_URGENTE_MEDICO')
                                               AND i.comunicacion_familiar_codigo = 'NO_COMUNICAR'
                                               AND NOT EXISTS (SELECT 1 FROM dbo.informes_derivacion rd WITH (FORCESEEK) WHERE rd.evento_id = i.id)
                                               AND EXISTS (SELECT 1 FROM dbo.suspensiones_residente s WITH (FORCESEEK)
                                                            WHERE s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL
                                                              AND s.transaccion_id = CURRENT_TRANSACTION_ID()
                                                              AND s.iniciada_por_cuenta_id = i.cerrado_por_cuenta_id AND s.iniciada_en = i.cerrado_en)))
                                 THEN 1 ELSE 0 END AS SystemClosure) sc
        WHERE i.residente_id <> d.residente_id OR i.centro_id <> d.centro_id
           OR (i.unidad_id <> d.unidad_id
               AND NOT (i.estado_codigo = d.estado_codigo AND d.estado_codigo <> 'CERRADO'
                        AND EXISTS (SELECT 1 FROM dbo.traslados_residente t
                                     WHERE t.residente_id = i.residente_id AND t.centro_id = i.centro_id
                                       AND t.unidad_origen_id = d.unidad_id AND t.unidad_destino_id = i.unidad_id
                                       AND t.transaccion_id = CURRENT_TRANSACTION_ID())))
           OR i.origen_codigo <> d.origen_codigo
           OR ISNULL(i.cierre_id, '00000000-0000-0000-0000-000000000000') <> ISNULL(d.cierre_id, '00000000-0000-0000-0000-000000000000')
           OR ISNULL(i.evento_clinico_id, '00000000-0000-0000-0000-000000000000') <> ISNULL(d.evento_clinico_id, '00000000-0000-0000-0000-000000000000')
           OR i.clasificacion_codigo <> d.clasificacion_codigo OR i.recibido_en <> d.recibido_en
           OR i.revision <> d.revision + 1
           OR (ISNULL(i.cierre_sistema_codigo, '') <> ISNULL(d.cierre_sistema_codigo, '') AND sc.SystemClosure = 0)
           OR (d.valoracion_medica_iniciada_por_cuenta_id IS NOT NULL
               AND (i.valoracion_medica_iniciada_por_cuenta_id <> d.valoracion_medica_iniciada_por_cuenta_id
                    OR i.valoracion_medica_iniciada_en <> d.valoracion_medica_iniciada_en))
           OR (i.estado_codigo IN ('PROTOCOLO_URGENTE', 'PROTOCOLO_URGENTE_MEDICO') AND i.estado_codigo <> d.estado_codigo
               AND EXISTS (SELECT 1 FROM dbo.informes_derivacion rd WITH (FORCESEEK) WHERE rd.evento_id = i.id)
               AND NOT EXISTS (SELECT 1 FROM dbo.vueltas_urgencias vu WITH (FORCESEEK)
                                WHERE vu.evento_id = i.id AND vu.accion_codigo = 'ANULACION' AND vu.transaccion_id = CURRENT_TRANSACTION_ID()))
           OR NOT (sc.SystemClosure = 1
                   OR (i.unidad_id <> d.unidad_id AND i.estado_codigo = d.estado_codigo)
                   OR (d.estado_codigo IN ('PENDIENTE', 'EN_VALORACION') AND i.estado_codigo = 'EN_VALORACION')
                   OR (d.estado_codigo IN ('EN_VALORACION', 'EN_SEGUIMIENTO')
                       AND i.estado_codigo IN ('EN_SEGUIMIENTO', 'ESCALADO_MEDICINA', 'PROTOCOLO_URGENTE', 'CERRADO'))
                   OR (d.estado_codigo = 'PROTOCOLO_URGENTE' AND i.estado_codigo IN ('PROTOCOLO_URGENTE', 'CERRADO'))
                   OR (d.estado_codigo IN ('ESCALADO_MEDICINA', 'EN_VALORACION_MEDICA') AND i.estado_codigo = 'EN_VALORACION_MEDICA')
                   OR (d.estado_codigo IN ('EN_VALORACION_MEDICA', 'CON_INDICACION_PENDIENTE', 'EN_SEGUIMIENTO_MEDICO')
                       AND i.estado_codigo IN ('CON_INDICACION_PENDIENTE', 'EN_SEGUIMIENTO_MEDICO', 'PROTOCOLO_URGENTE_MEDICO', 'CERRADO'))
                   OR (d.estado_codigo = 'PROTOCOLO_URGENTE_MEDICO' AND i.estado_codigo IN ('PROTOCOLO_URGENTE_MEDICO', 'CERRADO'))
                   OR (((d.estado_codigo = 'PROTOCOLO_URGENTE' AND i.estado_codigo = 'EN_VALORACION')
                        OR (d.estado_codigo = 'PROTOCOLO_URGENTE_MEDICO' AND i.estado_codigo = 'EN_VALORACION_MEDICA'))
                       AND EXISTS (SELECT 1 FROM dbo.vueltas_urgencias vu WITH (FORCESEEK)
                                    WHERE vu.evento_id = i.id AND vu.accion_codigo = 'REGISTRO' AND vu.transaccion_id = CURRENT_TRANSACTION_ID()))
                   OR (d.estado_codigo = 'ESCALADO_MEDICINA' AND i.estado_codigo = 'ESCALADO_MEDICINA'
                       AND EXISTS (SELECT 1 FROM dbo.informes_derivacion rd WITH (FORCESEEK) WHERE rd.evento_id = i.id))))
        THROW 50310, 'CLINICAL_EVENT_TRANSITION_INVALID', 1;
END;
GO
