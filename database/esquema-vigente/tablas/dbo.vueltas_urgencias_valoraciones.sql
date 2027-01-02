-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.vueltas_urgencias_valoraciones (
    id UNIQUEIDENTIFIER NOT NULL,
    registro_id UNIQUEIDENTIFIER NOT NULL,
    numero INT NOT NULL,
    accion_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    motivo_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NULL,
    evento_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    estado_habitual NVARCHAR(1000) NULL,
    cambios NVARCHAR(1000) NULL,
    vigilancia NVARCHAR(1000) NULL,
    perfil_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    registrado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    registrado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_vuv PRIMARY KEY CLUSTERED (id),
    CONSTRAINT UQ_vuv_cadena UNIQUE NONCLUSTERED (registro_id, numero),
    CONSTRAINT UQ_vuv_evento UNIQUE NONCLUSTERED (id, evento_id),
    CONSTRAINT FK_vuv_evento FOREIGN KEY (evento_id, residente_id, centro_id) REFERENCES dbo.eventos_asistenciales (id, residente_id, centro_id),
    CONSTRAINT FK_vuv_informe FOREIGN KEY (evento_id) REFERENCES dbo.informes_derivacion (evento_id),
    CONSTRAINT FK_vuv_registrado_por FOREIGN KEY (registrado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_vuv_registro FOREIGN KEY (registro_id, evento_id) REFERENCES dbo.vueltas_urgencias_valoraciones (id, evento_id),
    CONSTRAINT CK_vuv_accion CHECK ([accion_codigo]='REGISTRO' AND [registro_id]=[id] AND [numero]=(1) AND [motivo_codigo] IS NULL OR [accion_codigo]='CORRECCION' AND [registro_id]<>[id] AND [numero]>(1) AND [motivo_codigo] IS NOT NULL AND [motivo_codigo]='DATO_MAL_ANOTADO' OR [accion_codigo]='ANULACION' AND [registro_id]<>[id] AND [numero]>(1) AND [motivo_codigo] IS NOT NULL AND ([motivo_codigo]='TODAVIA_NO_HABIA_VUELTO' OR [motivo_codigo]='RESIDENTE_EQUIVOCADO')),
    CONSTRAINT CK_vuv_contenido CHECK ([accion_codigo]='ANULACION' AND [estado_habitual] IS NULL AND [cambios] IS NULL AND [vigilancia] IS NULL OR [accion_codigo]<>'ANULACION' AND coalesce([estado_habitual],[cambios],[vigilancia]) IS NOT NULL),
    CONSTRAINT CK_vuv_perfil CHECK ([perfil_codigo]='MEDICINA' OR [perfil_codigo]='ENFERMERIA'),
    CONSTRAINT CK_vuv_textos CHECK (([estado_habitual] IS NULL OR len(ltrim(rtrim([estado_habitual])))>(0)) AND ([cambios] IS NULL OR len(ltrim(rtrim([cambios])))>(0)) AND ([vigilancia] IS NULL OR len(ltrim(rtrim([vigilancia])))>(0)))
);
GO
CREATE NONCLUSTERED INDEX IX_vuv_centro ON dbo.vueltas_urgencias_valoraciones (centro_id, residente_id);
CREATE NONCLUSTERED INDEX IX_vuv_evento ON dbo.vueltas_urgencias_valoraciones (evento_id, registrado_en);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.vueltas_urgencias_valoraciones AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.vueltas_urgencias_valoraciones AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.vueltas_urgencias_valoraciones;
GO

/* La misma cadena; una valoración solo la corrige quien la escribió (Orlando, 2027-01-02). */
CREATE TRIGGER dbo.TR_vuv_guard ON dbo.vueltas_urgencias_valoraciones AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                ON s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL
               WHERE ISNULL(i.motivo_codigo, '') <> 'RESIDENTE_EQUIVOCADO')
        THROW 50454, 'RESIDENT_SUSPENDED', 1;

    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.eventos_asistenciales ea ON ea.id = i.evento_id
         WHERE (ea.estado_codigo = 'CERRADO' AND ISNULL(i.motivo_codigo, '') <> 'RESIDENTE_EQUIVOCADO')
            OR (i.accion_codigo <> 'REGISTRO'
                AND NOT EXISTS (SELECT 1 FROM dbo.vueltas_urgencias_valoraciones a
                                 WHERE a.registro_id = i.registro_id AND a.numero = i.numero - 1
                                   AND (a.accion_codigo <> 'ANULACION' OR (i.motivo_codigo = 'RESIDENTE_EQUIVOCADO' AND a.motivo_codigo <> 'RESIDENTE_EQUIVOCADO'))
                                   AND (i.accion_codigo = 'ANULACION' OR a.registrado_por_cuenta_id = i.registrado_por_cuenta_id))))
        THROW 51270, 'EMERGENCY_RETURN_NOT_APPLICABLE', 1;
END;
GO
CREATE TRIGGER dbo.TR_vuv_immutable ON dbo.vueltas_urgencias_valoraciones INSTEAD OF UPDATE, DELETE AS
    THROW 51271, 'EMERGENCY_RETURN_IMMUTABLE', 1;
GO
