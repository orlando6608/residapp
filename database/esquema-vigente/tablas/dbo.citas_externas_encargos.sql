-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.citas_externas_encargos (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    cita_id UNIQUEIDENTIFIER NOT NULL,
    ambito_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    numero INT NOT NULL,
    accion_codigo NVARCHAR(24) COLLATE Latin1_General_100_BIN2 NOT NULL,
    vinculo_id UNIQUEIDENTIFIER NOT NULL,
    actor_perfil_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    fecha_cita DATE NOT NULL,
    cambiado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_cexta PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_cexta_cita FOREIGN KEY (centro_id, cita_id) REFERENCES dbo.citas_externas (centro_id, id),
    CONSTRAINT FK_cexta_vinculo FOREIGN KEY (centro_id, vinculo_id) REFERENCES dbo.residentes_familiares (centro_id, id),
    CONSTRAINT CK_cexta_accion CHECK ([accion_codigo]='LIBERADO_AUTOMATICO' OR [accion_codigo]='SOLTAR' OR [accion_codigo]='ME_ENCARGO'),
    CONSTRAINT CK_cexta_actor CHECK ([accion_codigo]='LIBERADO_AUTOMATICO' AND [actor_perfil_codigo]='SISTEMA' OR ([accion_codigo]='SOLTAR' OR [accion_codigo]='ME_ENCARGO') AND [actor_perfil_codigo]='FAMILIAR'),
    CONSTRAINT CK_cexta_ambito CHECK ([ambito_codigo]='ACOMPANANTE' OR [ambito_codigo]='TRANSPORTE'),
    CONSTRAINT CK_cexta_numero CHECK ([numero]>=(1))
);
GO
CREATE NONCLUSTERED INDEX IX_cexta_vinculo ON dbo.citas_externas_encargos (centro_id, vinculo_id);
CREATE UNIQUE NONCLUSTERED INDEX UX_cexta_numero ON dbo.citas_externas_encargos (cita_id, ambito_codigo, numero);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_externas_encargos AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_externas_encargos AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_externas_encargos;
GO

/* ---- Solo se añade, y la secuencia ---- */

CREATE TRIGGER dbo.TR_cexta_immutable ON dbo.citas_externas_encargos INSTEAD OF UPDATE, DELETE AS
    THROW 50942, 'EXTERNAL_APPOINTMENT_FAMILY_ACTION_IMMUTABLE', 1;
GO
/*
 * Interbloqueos (error 1205) de las acciones de la familia en las citas externas, vistos en la CI (PR #347 el 2026-11-19 y PR #357 el 2026-11-20) y reproducidos en local con una base nueva y
 * sin datos («Cómo reproducir el CI en local», lecciones técnicas): cientos por vuelta, con el grafo de system_health sobre citas_externas_no_puedo (UX_cextr_numero) y
 * citas_externas_encargos (PK_cexta y UX_cexta_numero).
 *
 * Causa, en este script: los dos triggers de secuencia buscaban la fila anterior con un LEFT JOIN y, con las tablas casi vacías, el plan recorría la clave primaria en vez de buscar por
 * (cita, ámbito|vínculo, número): lecturas compartidas sobre PK_cexta contra la inserción de otra transacción (el mismo caso que 0056). WITH (FORCESEEK) obliga a buscar por clave.
 * Misma lógica y mismos códigos de error (50943, 50944, 50948); no cambia qué se guarda, quién lo ve, los permisos ni la seguridad por filas.
 *
 * La otra mitad de la causa no es de esquema: dos lecturas de SqlFamilyExternalAppointments.Encargos llevaban HOLDLOCK (bloqueos de rango sobre UX_cexta_numero y UX_cextr_numero, que
 * chocaban entre citas vecinas del índice). Ya no lo llevan: cada acción bloquea la fila de su cita (UPDLOCK) y el índice único decide quién gana.
 */

CREATE TRIGGER dbo.TR_cexta_reglas ON dbo.citas_externas_encargos AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN dbo.citas_externas c ON c.centro_id = i.centro_id AND c.id = i.cita_id
          JOIN dbo.residentes_familiares link ON link.centro_id = i.centro_id AND link.id = i.vinculo_id
         WHERE link.residente_id <> c.residente_id)
        THROW 50944, 'EXTERNAL_APPOINTMENT_LINK_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.citas_externas_encargos previous WITH (FORCESEEK) ON previous.cita_id = i.cita_id AND previous.ambito_codigo = i.ambito_codigo AND previous.numero = i.numero - 1
         WHERE (i.numero = 1 AND i.accion_codigo <> 'ME_ENCARGO')
            OR (i.numero > 1 AND (previous.id IS NULL
                OR (i.accion_codigo = 'ME_ENCARGO' AND previous.accion_codigo = 'ME_ENCARGO')
                OR (i.accion_codigo IN ('SOLTAR', 'LIBERADO_AUTOMATICO') AND (previous.accion_codigo <> 'ME_ENCARGO' OR previous.vinculo_id <> i.vinculo_id)))))
        THROW 50943, 'EXTERNAL_APPOINTMENT_ARRANGEMENT_SEQUENCE_INVALID', 1;
END;
GO
