-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.vueltas_urgencias (
    id UNIQUEIDENTIFIER NOT NULL,
    registro_id UNIQUEIDENTIFIER NOT NULL,
    numero INT NOT NULL,
    accion_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    motivo_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NULL,
    evento_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    llegada_en DATETIME2(3) NULL,
    informe_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NULL,
    que_hacer NVARCHAR(2000) NULL,
    cambios_tratamiento NVARCHAR(2000) NULL,
    controles_citas NVARCHAR(2000) NULL,
    volver_a_consultar NVARCHAR(2000) NULL,
    ubicacion_informe NVARCHAR(200) NULL,
    perfil_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    registrado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    registrado_en DATETIME2(3) NOT NULL,
    transaccion_id BIGINT NOT NULL CONSTRAINT DF_vu_transaccion DEFAULT (current_transaction_id()),
    CONSTRAINT PK_vu PRIMARY KEY CLUSTERED (id),
    CONSTRAINT UQ_vu_cadena UNIQUE NONCLUSTERED (registro_id, numero),
    CONSTRAINT UQ_vu_evento UNIQUE NONCLUSTERED (id, evento_id),
    CONSTRAINT FK_vu_evento FOREIGN KEY (evento_id, residente_id, centro_id) REFERENCES dbo.eventos_asistenciales (id, residente_id, centro_id),
    CONSTRAINT FK_vu_informe FOREIGN KEY (evento_id) REFERENCES dbo.informes_derivacion (evento_id),
    CONSTRAINT FK_vu_registrado_por FOREIGN KEY (registrado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_vu_registro FOREIGN KEY (registro_id, evento_id) REFERENCES dbo.vueltas_urgencias (id, evento_id),
    CONSTRAINT CK_vu_accion CHECK ([accion_codigo]='REGISTRO' AND [registro_id]=[id] AND [numero]=(1) AND [motivo_codigo] IS NULL OR [accion_codigo]='CORRECCION' AND [registro_id]<>[id] AND [numero]>(1) AND [motivo_codigo] IS NOT NULL AND [motivo_codigo]='DATO_MAL_ANOTADO' OR [accion_codigo]='ANULACION' AND [registro_id]<>[id] AND [numero]>(1) AND [motivo_codigo] IS NOT NULL AND ([motivo_codigo]='TODAVIA_NO_HABIA_VUELTO' OR [motivo_codigo]='RESIDENTE_EQUIVOCADO')),
    CONSTRAINT CK_vu_contenido CHECK ([accion_codigo]='ANULACION' AND [llegada_en] IS NULL AND [informe_codigo] IS NULL AND [que_hacer] IS NULL AND [cambios_tratamiento] IS NULL AND [controles_citas] IS NULL AND [volver_a_consultar] IS NULL AND [ubicacion_informe] IS NULL OR [accion_codigo]<>'ANULACION' AND [llegada_en] IS NOT NULL AND [informe_codigo] IS NOT NULL),
    CONSTRAINT CK_vu_informe CHECK ([informe_codigo]='SIN_NUEVAS_INDICACIONES' OR [informe_codigo]='INCOMPLETO_O_ILEGIBLE' OR [informe_codigo]='SIN_INFORME' OR [informe_codigo]='CON_INFORME'),
    CONSTRAINT CK_vu_no_futuro CHECK ([llegada_en]<=dateadd(minute,(5),[registrado_en])),
    CONSTRAINT CK_vu_perfil CHECK ([perfil_codigo]='MEDICINA' OR [perfil_codigo]='ENFERMERIA'),
    CONSTRAINT CK_vu_resumen CHECK (isnull([informe_codigo],'')<>'CON_INFORME' OR coalesce([que_hacer],[cambios_tratamiento],[controles_citas],[volver_a_consultar]) IS NOT NULL),
    CONSTRAINT CK_vu_textos CHECK (([que_hacer] IS NULL OR len(ltrim(rtrim([que_hacer])))>(0)) AND ([cambios_tratamiento] IS NULL OR len(ltrim(rtrim([cambios_tratamiento])))>(0)) AND ([controles_citas] IS NULL OR len(ltrim(rtrim([controles_citas])))>(0)) AND ([volver_a_consultar] IS NULL OR len(ltrim(rtrim([volver_a_consultar])))>(0)) AND ([ubicacion_informe] IS NULL OR len(ltrim(rtrim([ubicacion_informe])))>(0)))
);
GO
CREATE NONCLUSTERED INDEX IX_vu_centro ON dbo.vueltas_urgencias (centro_id, residente_id);
CREATE NONCLUSTERED INDEX IX_vu_evento ON dbo.vueltas_urgencias (evento_id, accion_codigo);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.vueltas_urgencias AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.vueltas_urgencias AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.vueltas_urgencias;
GO

/* Una sola vuelta vigente por episodio; cada corrección o anulación sigue a la anterior y después de una anulación solo cabe la de residente equivocado. La
   llegada no es anterior a la firma del informe (se compara por minutos, que es como se escribe). Con el episodio cerrado o el residente suspendido, tampoco cabe
   otra cosa que anular por residente equivocado. */
CREATE TRIGGER dbo.TR_vu_guard ON dbo.vueltas_urgencias AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                ON s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL
               WHERE ISNULL(i.motivo_codigo, '') <> 'RESIDENTE_EQUIVOCADO')
        THROW 50454, 'RESIDENT_SUSPENDED', 1;

    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN dbo.eventos_asistenciales ea ON ea.id = i.evento_id
          JOIN dbo.informes_derivacion rd WITH (FORCESEEK) ON rd.evento_id = i.evento_id
         WHERE (ea.estado_codigo = 'CERRADO' AND ISNULL(i.motivo_codigo, '') <> 'RESIDENTE_EQUIVOCADO')
            OR DATEADD(MINUTE, 1, i.llegada_en) <= rd.firmado_en
            OR (i.accion_codigo <> 'REGISTRO'
                AND NOT EXISTS (SELECT 1 FROM dbo.vueltas_urgencias a
                                 WHERE a.registro_id = i.registro_id AND a.numero = i.numero - 1
                                   AND (a.accion_codigo <> 'ANULACION' OR (i.motivo_codigo = 'RESIDENTE_EQUIVOCADO' AND a.motivo_codigo <> 'RESIDENTE_EQUIVOCADO'))))
            OR (i.accion_codigo = 'REGISTRO'
                AND EXISTS (SELECT 1 FROM dbo.vueltas_urgencias a
                             WHERE a.evento_id = i.evento_id AND a.accion_codigo = 'REGISTRO' AND a.id <> i.id
                               AND NOT EXISTS (SELECT 1 FROM dbo.vueltas_urgencias x WHERE x.registro_id = a.id AND x.accion_codigo = 'ANULACION'))))
        THROW 51270, 'EMERGENCY_RETURN_NOT_APPLICABLE', 1;
END;
GO

CREATE TRIGGER dbo.TR_vu_immutable ON dbo.vueltas_urgencias INSTEAD OF UPDATE, DELETE AS
    THROW 51271, 'EMERGENCY_RETURN_IMMUTABLE', 1;
GO
