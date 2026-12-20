-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.operaciones_idempotencia (
    id UNIQUEIDENTIFIER NOT NULL,
    cuenta_id UNIQUEIDENTIFIER NOT NULL,
    accion_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    operacion_id UNIQUEIDENTIFIER NOT NULL,
    hash_solicitud CHAR(64) COLLATE Latin1_General_100_BIN2 NOT NULL,
    estado NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_idem_status DEFAULT ('IN_PROGRESS'),
    recurso_resultado_id UNIQUEIDENTIFIER NULL,
    resultado_json NVARCHAR(MAX) NULL,
    creado_en DATETIME2(3) NOT NULL,
    completado_en DATETIME2(3) NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    CONSTRAINT PK_idem PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_idem_account FOREIGN KEY (cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_idem_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT CK_idem_action CHECK ([accion_codigo]='CLINICAL_EVENT_CLOSE_DISCHARGE' OR [accion_codigo]='REFERRAL_REPORT_SIGN' OR [accion_codigo]='CLINICAL_EVENT_CLOSE' OR [accion_codigo]='CLINICAL_EVENT_REGISTER' OR [accion_codigo]='BASELINE_DRAFT_CREATE' OR [accion_codigo]='DAILY_CLOSURE_CHANGE_REPORTED' OR [accion_codigo]='DAILY_CLOSURE_NOT_ASSESSABLE' OR [accion_codigo]='DAILY_CLOSURE_NO_CHANGE' OR [accion_codigo]='CLINICAL_DETAIL_READ' OR [accion_codigo]='BASELINE_SIGN' OR [accion_codigo]='RESIDENT_CREATE'),
    CONSTRAINT CK_idem_result CHECK ([estado]='IN_PROGRESS' AND [recurso_resultado_id] IS NULL AND [resultado_json] IS NULL AND [completado_en] IS NULL OR [estado]='SUCCEEDED' AND [recurso_resultado_id] IS NOT NULL AND [resultado_json] IS NOT NULL AND isjson([resultado_json])=(1) AND [completado_en] IS NOT NULL),
    CONSTRAINT CK_idem_status CHECK ([estado]='SUCCEEDED' OR [estado]='IN_PROGRESS')
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_idem_operation ON dbo.operaciones_idempotencia (cuenta_id, accion_codigo, operacion_id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.operaciones_idempotencia AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.operaciones_idempotencia AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.operaciones_idempotencia;
GO
CREATE TRIGGER dbo.TR_idem_no_delete ON dbo.operaciones_idempotencia INSTEAD OF DELETE AS
    THROW 50211, 'IDEMPOTENCY_OPERATION_IMMUTABLE', 1;
GO
-- Traduce idempotency_operations_transition_guard (solo IN_PROGRESS -> SUCCEEDED, resto de campos
-- inmutables) y _no_delete.
CREATE TRIGGER dbo.TR_idem_transition_guard ON dbo.operaciones_idempotencia AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM deleted d JOIN inserted i ON i.id = d.id
        WHERE d.estado <> 'IN_PROGRESS' OR i.cuenta_id <> d.cuenta_id OR i.accion_codigo <> d.accion_codigo
           OR i.operacion_id <> d.operacion_id OR i.hash_solicitud <> d.hash_solicitud OR i.creado_en <> d.creado_en
           OR i.estado <> 'SUCCEEDED')
        THROW 50210, 'IDEMPOTENCY_OPERATION_IMMUTABLE', 1;
END;
GO
