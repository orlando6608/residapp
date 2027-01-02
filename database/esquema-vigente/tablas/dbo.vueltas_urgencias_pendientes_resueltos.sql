-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.vueltas_urgencias_pendientes_resueltos (
    id UNIQUEIDENTIFIER NOT NULL,
    pendiente_id UNIQUEIDENTIFIER NOT NULL,
    evento_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    resultado_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    motivo_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NULL,
    nota NVARCHAR(500) NULL,
    perfil_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    registrado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    registrado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_vupr PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_vupr_pendiente FOREIGN KEY (pendiente_id, evento_id, residente_id, centro_id) REFERENCES dbo.vueltas_urgencias_pendientes (id, evento_id, residente_id, centro_id),
    CONSTRAINT FK_vupr_registrado_por FOREIGN KEY (registrado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_vupr_perfil CHECK ([perfil_codigo]='MEDICINA' OR [perfil_codigo]='ENFERMERIA'),
    CONSTRAINT CK_vupr_resultado CHECK ([resultado_codigo]='CONSEGUIDO' AND [motivo_codigo] IS NULL AND ([nota] IS NULL OR len(ltrim(rtrim([nota])))>(0)) OR [resultado_codigo]='NO_CONSEGUIDO' AND [motivo_codigo] IS NULL AND len(ltrim(rtrim(isnull([nota],''))))>(0) OR [resultado_codigo]='ANULADO' AND [nota] IS NULL AND [motivo_codigo] IS NOT NULL AND ([motivo_codigo]='TODAVIA_NO_HABIA_VUELTO' OR [motivo_codigo]='RESIDENTE_EQUIVOCADO' OR [motivo_codigo]='DATO_MAL_ANOTADO'))
);
GO
CREATE NONCLUSTERED INDEX IX_vupr_centro ON dbo.vueltas_urgencias_pendientes_resueltos (centro_id, residente_id);
CREATE NONCLUSTERED INDEX IX_vupr_evento ON dbo.vueltas_urgencias_pendientes_resueltos (evento_id);
CREATE UNIQUE NONCLUSTERED INDEX UX_vupr_anulado ON dbo.vueltas_urgencias_pendientes_resueltos (pendiente_id, motivo_codigo) WHERE ([resultado_codigo]='ANULADO');
CREATE UNIQUE NONCLUSTERED INDEX UX_vupr_resuelto ON dbo.vueltas_urgencias_pendientes_resueltos (pendiente_id) WHERE ([resultado_codigo]<>'ANULADO');
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.vueltas_urgencias_pendientes_resueltos AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.vueltas_urgencias_pendientes_resueltos AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.vueltas_urgencias_pendientes_resueltos;
GO

/* Un pendiente anulado ya no se resuelve ni se anula otra vez, salvo por residente equivocado. */
CREATE TRIGGER dbo.TR_vupr_guard ON dbo.vueltas_urgencias_pendientes_resueltos AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                ON s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL
               WHERE ISNULL(i.motivo_codigo, '') <> 'RESIDENTE_EQUIVOCADO')
        THROW 50454, 'RESIDENT_SUSPENDED', 1;

    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.eventos_asistenciales ea ON ea.id = i.evento_id
         WHERE (ea.estado_codigo = 'CERRADO' AND ISNULL(i.motivo_codigo, '') <> 'RESIDENTE_EQUIVOCADO')
            OR (ISNULL(i.motivo_codigo, '') <> 'RESIDENTE_EQUIVOCADO'
                AND EXISTS (SELECT 1 FROM dbo.vueltas_urgencias_pendientes_resueltos a
                             WHERE a.pendiente_id = i.pendiente_id AND a.resultado_codigo = 'ANULADO' AND a.id <> i.id)))
        THROW 51270, 'EMERGENCY_RETURN_NOT_APPLICABLE', 1;
END;
GO
CREATE TRIGGER dbo.TR_vupr_immutable ON dbo.vueltas_urgencias_pendientes_resueltos INSTEAD OF UPDATE, DELETE AS
    THROW 51271, 'EMERGENCY_RETURN_IMMUTABLE', 1;
GO
