-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.servicios_centro_constancia (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    servicio_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    numero INT NOT NULL,
    vigente BIT NOT NULL,
    motivo_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    referencia_solicitud NVARCHAR(40) COLLATE Latin1_General_100_BIN2 NULL,
    canal_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NULL,
    solicitud_recibida_en DATETIME2(3) NULL,
    cambiado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    cambiado_por_perfil NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cambiado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_servicios_centro_constancia PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_scc_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_scc_cuenta FOREIGN KEY (cambiado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_scc_alta_centro CHECK ([motivo_codigo]<>N'ALTA_CENTRO' OR [numero]=(1) AND [vigente]=(1)),
    CONSTRAINT CK_scc_motivo CHECK ([motivo_codigo]=N'ERROR_DE_ALTA' OR [motivo_codigo]=N'PETICION_CENTRO' OR [motivo_codigo]=N'ALTA_CENTRO'),
    CONSTRAINT CK_scc_numero CHECK ([numero]>=(1)),
    CONSTRAINT CK_scc_perfil CHECK ([cambiado_por_perfil]=N'PLATAFORMA'),
    CONSTRAINT CK_scc_peticion CHECK ([motivo_codigo]=N'PETICION_CENTRO' AND [referencia_solicitud] IS NOT NULL AND len(ltrim(rtrim([referencia_solicitud])))>(0) AND [canal_codigo] IS NOT NULL AND ([canal_codigo]=N'OTRO' OR [canal_codigo]=N'TICKET' OR [canal_codigo]=N'TELEFONO' OR [canal_codigo]=N'CORREO') AND [solicitud_recibida_en] IS NOT NULL AND [solicitud_recibida_en]<=[cambiado_en] OR [motivo_codigo]<>N'PETICION_CENTRO' AND [referencia_solicitud] IS NULL AND [canal_codigo] IS NULL AND [solicitud_recibida_en] IS NULL),
    CONSTRAINT CK_scc_servicio CHECK (([servicio_codigo]=N'CENTRO_DE_DIA' OR [servicio_codigo]=N'RESIDENCIA') AND datalength([servicio_codigo])=(2)*len([servicio_codigo]))
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_scc_numero ON dbo.servicios_centro_constancia (centro_id, servicio_codigo, numero);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.servicios_centro_constancia AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_estructura_escribe]([centro_id],[cambiado_por_cuenta_id],[cambiado_por_perfil])) ON dbo.servicios_centro_constancia AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_o_plataforma]([centro_id])) ON dbo.servicios_centro_constancia;
GO

CREATE TRIGGER dbo.TR_scc_immutable ON dbo.servicios_centro_constancia INSTEAD OF UPDATE, DELETE AS
    THROW 51193, 'CENTER_SERVICES_HISTORY_IMMUTABLE', 1;
GO

/* Solo la escriben los procedimientos (la aplicación tiene DENY; esto cubre además a quien la toque a mano). ALTA_CENTRO es la primera línea del centro. Cada línea sigue a la anterior de su
   servicio y cambia su estado; la primera de un servicio de un centro anterior al script puede ser una corrección, sin línea previa. Cada línea anuncia el cambio de la lista que se hace justo
   después, en la misma transacción (vigente si el servicio aún no está, no vigente si aún está), y TR_sc_reglas exige que la lista acabe como dice la última línea. */
CREATE TRIGGER dbo.TR_scc_valid ON dbo.servicios_centro_constancia AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF IS_MEMBER(N'db_owner') = 0
       OR EXISTS (SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id WHERE c.codigo = N'PLATAFORMA')
        THROW 51194, 'CENTER_SERVICES_HISTORY_INVALID', 1;
    -- Hasta el 0127 no hay vía para añadir ni dar de baja un servicio a petición del centro.
    IF EXISTS (SELECT 1 FROM inserted WHERE motivo_codigo = N'PETICION_CENTRO')
        THROW 51194, 'CENTER_SERVICES_HISTORY_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE i.motivo_codigo = N'ALTA_CENTRO'
           AND (EXISTS (SELECT 1 FROM dbo.servicios_centro_constancia x WITH (FORCESEEK (UX_scc_numero (centro_id))) WHERE x.centro_id = i.centro_id AND x.id <> i.id)
                -- Ni en un centro que ya tiene servicio (uno anterior al script, sin líneas): la línea del alta precede a su fila de la lista.
                OR EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (FORCESEEK) WHERE s.centro_id = i.centro_id)))
        THROW 51194, 'CENTER_SERVICES_HISTORY_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.servicios_centro_constancia previous WITH (FORCESEEK)
                 ON previous.centro_id = i.centro_id AND previous.servicio_codigo = i.servicio_codigo AND previous.numero = i.numero - 1
         WHERE i.numero > 1 AND (previous.id IS NULL OR previous.vigente = i.vigente))
        THROW 51194, 'CENTER_SERVICES_HISTORY_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE i.vigente = CASE WHEN EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = i.servicio_codigo) THEN 1 ELSE 0 END)
        THROW 51194, 'CENTER_SERVICES_HISTORY_INVALID', 1;
END;
GO
