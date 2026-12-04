-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.familiares (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    nombre_visible NVARCHAR(200) NOT NULL,
    telefono NVARCHAR(32) NOT NULL,
    correo NVARCHAR(254) NULL,
    creado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    creado_en DATETIME2(3) NOT NULL,
    cuenta_id UNIQUEIDENTIFIER NULL,
    correo_confirmado_en DATETIME2(3) NULL,
    correo_confirmado_por_cuenta_id UNIQUEIDENTIFIER NULL,
    anonimizado_en DATETIME2(3) NULL,
    anonimizado_por_cuenta_id UNIQUEIDENTIFIER NULL,
    anonimizado_motivo_codigo NVARCHAR(40) COLLATE Latin1_General_100_BIN2 NULL,
    avisos_baja_en DATETIME2(3) NULL,
    avisos_baja_por_cuenta_id UNIQUEIDENTIFIER NULL,
    CONSTRAINT PK_familiares PRIMARY KEY CLUSTERED (id),
    CONSTRAINT UQ_fam_centro UNIQUE NONCLUSTERED (centro_id, id),
    CONSTRAINT FK_fam_anonimizado_por FOREIGN KEY (anonimizado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_fam_avisos_baja_por FOREIGN KEY (avisos_baja_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_fam_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_fam_correo_confirmado_cuenta FOREIGN KEY (correo_confirmado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_fam_creado_por FOREIGN KEY (creado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_fam_cuenta FOREIGN KEY (cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_fam_anonimizado CHECK ([anonimizado_en] IS NULL AND [anonimizado_por_cuenta_id] IS NULL AND [anonimizado_motivo_codigo] IS NULL OR [anonimizado_en] IS NOT NULL AND [anonimizado_por_cuenta_id] IS NOT NULL AND ([anonimizado_motivo_codigo]='INICIATIVA_DEL_CENTRO' OR [anonimizado_motivo_codigo]='PETICION_DE_ALLEGADOS_O_HEREDEROS' OR [anonimizado_motivo_codigo]='PETICION_DE_REPRESENTANTE' OR [anonimizado_motivo_codigo]='PETICION_DEL_INTERESADO') AND [nombre_visible]=N'Persona anonimizada' AND [telefono]=N'-' AND [correo] IS NULL AND [correo_confirmado_en] IS NULL AND [correo_confirmado_por_cuenta_id] IS NULL AND [avisos_baja_en] IS NULL AND [avisos_baja_por_cuenta_id] IS NULL),
    CONSTRAINT CK_fam_avisos_baja CHECK ([avisos_baja_en] IS NULL AND [avisos_baja_por_cuenta_id] IS NULL OR [avisos_baja_en] IS NOT NULL AND [avisos_baja_por_cuenta_id] IS NOT NULL),
    CONSTRAINT CK_fam_correo CHECK ([correo] IS NULL OR len(ltrim(rtrim([correo])))>(0)),
    CONSTRAINT CK_fam_correo_confirmado_par CHECK ([correo_confirmado_en] IS NULL AND [correo_confirmado_por_cuenta_id] IS NULL OR [correo_confirmado_en] IS NOT NULL AND [correo_confirmado_por_cuenta_id] IS NOT NULL),
    CONSTRAINT CK_fam_nombre CHECK (len(ltrim(rtrim([nombre_visible])))>(0)),
    CONSTRAINT CK_fam_telefono CHECK (len(ltrim(rtrim([telefono])))>(0))
);
GO
CREATE NONCLUSTERED INDEX IX_familiares_cuenta ON dbo.familiares (cuenta_id) INCLUDE (centro_id, correo, correo_confirmado_en);
CREATE UNIQUE NONCLUSTERED INDEX UX_fam_cuenta ON dbo.familiares (centro_id, cuenta_id) WHERE ([cuenta_id] IS NOT NULL);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.familiares AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.familiares AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.familiares;
GO

CREATE TRIGGER dbo.TR_fam_correo_confirmado ON dbo.familiares AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    -- Cambiar o quitar la dirección quita la marca, salvo que el mismo UPDATE ponga otra más reciente (la acción de confirmar sobre la dirección nueva).
    -- Se compara byte a byte (BIN2): pasar «A@x.org» a «a@x.org» también es un cambio de dirección.
    -- WITH (FORCESEEK): buscar por clave y no recorrer la tabla entera, como en 0056 (con la tabla casi vacía el plan la recorre y se bloquea con otras transacciones).
    UPDATE f
       SET correo_confirmado_en = NULL, correo_confirmado_por_cuenta_id = NULL
      FROM inserted i
      JOIN deleted d ON d.id = i.id
      JOIN dbo.familiares f WITH (FORCESEEK) ON f.id = i.id
     WHERE i.correo_confirmado_en IS NOT NULL
       AND ISNULL(i.correo, N'') COLLATE Latin1_General_100_BIN2 <> ISNULL(d.correo, N'') COLLATE Latin1_General_100_BIN2
       AND d.correo_confirmado_en IS NOT NULL AND i.correo_confirmado_en <= d.correo_confirmado_en;

    -- Una marca sin dirección no existe. Se decide con inserted y deleted, sin volver a leer la tabla: la fila que acaba de quedar sin marca por el UPDATE de arriba
    -- (dirección quitada) no cuenta.
    IF EXISTS (
        SELECT 1 FROM inserted i LEFT JOIN deleted d ON d.id = i.id
         WHERE i.correo IS NULL AND i.correo_confirmado_en IS NOT NULL
           AND NOT (d.id IS NOT NULL AND d.correo IS NOT NULL AND d.correo_confirmado_en IS NOT NULL AND i.correo_confirmado_en <= d.correo_confirmado_en))
        THROW 50840, 'FAMILY_EMAIL_CONFIRMATION_INVALID', 1;
END;
GO

CREATE TRIGGER dbo.TR_fam_no_delete ON dbo.familiares INSTEAD OF DELETE AS
    THROW 50401, 'FAMILY_MEMBER_DELETE_FORBIDDEN', 1;
GO

CREATE TRIGGER dbo.TR_fam_update_guard ON dbo.familiares AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM deleted d JOIN inserted i ON i.id = d.id
        WHERE i.centro_id <> d.centro_id OR i.creado_por_cuenta_id <> d.creado_por_cuenta_id OR i.creado_en <> d.creado_en)
        THROW 50400, 'FAMILY_MEMBER_UPDATE_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM deleted d JOIN inserted i ON i.id = d.id
        WHERE d.cuenta_id IS NOT NULL AND (i.cuenta_id IS NULL OR i.cuenta_id <> d.cuenta_id))
        THROW 50407, 'FAMILY_PORTAL_ACCOUNT_IMMUTABLE', 1;
    IF EXISTS (
        SELECT 1 FROM deleted d JOIN inserted i ON i.id = d.id
        WHERE d.anonimizado_en IS NOT NULL
          AND (i.anonimizado_en IS NULL OR i.anonimizado_en <> d.anonimizado_en OR i.anonimizado_por_cuenta_id <> d.anonimizado_por_cuenta_id
               OR i.anonimizado_motivo_codigo <> d.anonimizado_motivo_codigo OR (d.cuenta_id IS NULL AND i.cuenta_id IS NOT NULL)))
        THROW 50870, 'FAMILY_MEMBER_ANONYMIZED_IMMUTABLE', 1;
END;
GO
