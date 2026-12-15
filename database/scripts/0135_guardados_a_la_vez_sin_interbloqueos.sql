/*
 * 0135 — Guardar lo mismo en varios centros a la vez deja de interbloquearse (error 1205) en ocho tablas de solo añadir.
 *
 * Los disparadores que comprueban que cada fila sigue a la anterior la buscaban sin usar un índice: con pocas filas, SQL Server recorría la tabla entera y esperaba a la fila que otro centro acababa
 * de insertar, que a su vez esperaba a la suya. Se cancelaba uno de los dos cambios, sin dejar datos a medias. Con ocho centros a la vez y una base recién creada se cancelaban más de 100 intentos por
 * cada 80 cambios (prueba: GuardadosALaVezTests). Azure lee con READ_COMMITTED_SNAPSHOT, donde falla mucho menos; las bases locales y la de la CI, no.
 *
 * Ahora la buscan por su índice único (FORCESEEK), como en el 0118, el 0131, el 0133 y el 0134. El resto del arreglo (los bloqueos que se piden desde la aplicación) va en el código del mismo PR.
 *
 * Las reglas, los códigos de error y los permisos no cambian. Sin tablas, columnas, índices ni datos nuevos.
 */

SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO

/* Solo ámbitos de Administración; el primer cambio es el número 1 y cada uno sigue al anterior y lo contradice. */
ALTER TRIGGER dbo.TR_apc_valid ON dbo.administraciones_principales_cambios AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.ambitos_perfil p ON p.id = i.ambito_perfil_id
         WHERE p.perfil_codigo <> 'ADMINISTRACION')
        THROW 50471, 'ADMIN_PRINCIPAL_PROFILE_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.administraciones_principales_cambios previous WITH (FORCESEEK (UX_apc_numero (ambito_perfil_id, numero)))
                 ON previous.ambito_perfil_id = i.ambito_perfil_id AND previous.numero = i.numero - 1
         WHERE (i.numero = 1 AND i.principal = 0)
            OR (i.numero > 1 AND (previous.id IS NULL OR previous.principal = i.principal)))
        THROW 50472, 'ADMIN_PRINCIPAL_SEQUENCE_INVALID', 1;
END;
GO

/* Encender exige una unidad de Centro de Día activa; apagar no se impide nunca. Cada cambio sigue al anterior y lo contradice (0127). */
ALTER TRIGGER dbo.TR_asc_reglas ON dbo.asistencia_centro AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id
         WHERE c.codigo = N'PLATAFORMA'
            OR (i.activa = 1 AND NOT EXISTS (SELECT 1 FROM dbo.unidades u WITH (READCOMMITTEDLOCK, FORCESEEK (UX_units_center_id (centro_id)))
                                              WHERE u.centro_id = i.centro_id AND u.estado = 'ACTIVE' AND u.tipo_de_servicio = N'CENTRO_DE_DIA')))
        THROW 51150, 'ASSISTANCE_CENTER_INVALID', 1;
    IF IS_MEMBER(N'db_owner') = 0 AND EXISTS (SELECT 1 FROM inserted WHERE cambiado_por_perfil = N'PLATAFORMA')
        THROW 51150, 'ASSISTANCE_CENTER_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.asistencia_centro previous WITH (FORCESEEK (UX_asc_numero (centro_id, numero))) ON previous.centro_id = i.centro_id AND previous.numero = i.numero - 1
         WHERE (i.numero = 1 AND i.activa = 0)
            OR (i.numero > 1 AND (previous.id IS NULL OR previous.activa = i.activa)))
        THROW 51151, 'ASSISTANCE_SEQUENCE_INVALID', 1;
END;
GO

/* No se enciende nada en el centro reservado de Plataforma; la primera fila es un encendido y cada una cambia el valor de la anterior. */
ALTER TRIGGER dbo.TR_cextfc_reglas ON dbo.citas_externas_familia_centro AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id WHERE c.codigo = 'PLATAFORMA')
        THROW 50941, 'EXTERNAL_APPOINTMENT_FAMILY_CENTER_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.citas_externas_familia_centro previous WITH (FORCESEEK (UX_cextfc_numero (centro_id, numero))) ON previous.centro_id = i.centro_id AND previous.numero = i.numero - 1
         WHERE (i.numero = 1 AND i.familia_ve = 0)
            OR (i.numero > 1 AND (previous.id IS NULL OR previous.familia_ve = i.familia_ve)))
        THROW 50940, 'EXTERNAL_APPOINTMENT_FAMILY_SEQUENCE_INVALID', 1;
END;
GO

/* Lo mismo, por residente: la primera fila es un «la familia no lo ve» y cada una cambia el valor de la anterior. */
ALTER TRIGGER dbo.TR_cextfr_reglas ON dbo.citas_externas_familia_residente AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.citas_externas_familia_residente previous WITH (FORCESEEK (UX_cextfr_numero (centro_id, residente_id, numero)))
                 ON previous.centro_id = i.centro_id AND previous.residente_id = i.residente_id AND previous.numero = i.numero - 1
         WHERE (i.numero = 1 AND i.familia_no_ve = 0)
            OR (i.numero > 1 AND (previous.id IS NULL OR previous.familia_no_ve = i.familia_no_ve)))
        THROW 50940, 'EXTERNAL_APPOINTMENT_FAMILY_SEQUENCE_INVALID', 1;
END;
GO

/* Ni en el centro reservado de Plataforma; cada fila cambia el valor de la anterior; no se encienden los correos con las familias apagadas. */
ALTER TRIGGER dbo.TR_cextcc_reglas ON dbo.citas_externas_correo_centro AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id WHERE c.codigo = 'PLATAFORMA')
        THROW 50945, 'EXTERNAL_APPOINTMENT_MAIL_CENTER_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.citas_externas_correo_centro previous WITH (FORCESEEK (UX_cextcc_numero (centro_id, numero))) ON previous.centro_id = i.centro_id AND previous.numero = i.numero - 1
         WHERE (i.numero = 1 AND i.correo_activo = 0)
            OR (i.numero > 1 AND (previous.id IS NULL OR previous.correo_activo = i.correo_activo)))
        THROW 50946, 'EXTERNAL_APPOINTMENT_MAIL_SEQUENCE_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE i.correo_activo = 1
           AND NOT EXISTS (SELECT 1 FROM dbo.citas_externas_familia_centro family WITH (FORCESEEK (UX_cextfc_numero (centro_id, numero)))
                            WHERE family.centro_id = i.centro_id AND family.familia_ve = 1
                              AND family.numero = (SELECT MAX(latest.numero) FROM dbo.citas_externas_familia_centro latest WITH (FORCESEEK (UX_cextfc_numero (centro_id))) WHERE latest.centro_id = family.centro_id)))
        THROW 50947, 'EXTERNAL_APPOINTMENT_MAIL_NEEDS_FAMILY', 1;
END;
GO

/* La primera fila es una baja de avisos y cada una cambia el valor de la anterior. */
ALTER TRIGGER dbo.TR_cextcf_reglas ON dbo.citas_externas_correo_familiar AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.citas_externas_correo_familiar previous WITH (FORCESEEK (UX_cextcf_numero (centro_id, familiar_id, numero))) ON previous.centro_id = i.centro_id AND previous.familiar_id = i.familiar_id AND previous.numero = i.numero - 1
         WHERE (i.numero = 1 AND i.sin_avisos = 0)
            OR (i.numero > 1 AND (previous.id IS NULL OR previous.sin_avisos = i.sin_avisos)))
        THROW 50946, 'EXTERNAL_APPOINTMENT_MAIL_SEQUENCE_INVALID', 1;
END;
GO

/* La primera corrección es la número 1 y cada una sigue a la anterior; el residente es el del comunicado; no se corrige tras la publicación anticipada ni a un residente suspendido. */
ALTER TRIGGER dbo.TR_cfc_valid ON dbo.comunicaciones_familiares_correcciones AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.comunicaciones_familiares_correcciones previous WITH (FORCESEEK (UX_cfc_numero (comunicacion_id, numero)))
                 ON previous.comunicacion_id = i.comunicacion_id AND previous.numero = i.numero - 1
         WHERE i.numero > 1 AND previous.id IS NULL)
        THROW 50491, 'FAMILY_COMMUNICATION_CORRECTION_SEQUENCE_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN dbo.comunicaciones_familiares_publicacion_anticipada early ON early.comunicacion_id = i.comunicacion_id)
        THROW 50492, 'FAMILY_COMMUNICATION_CORRECTION_CLOSED', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.comunicaciones_familiares family ON family.id = i.comunicacion_id AND family.residente_id = i.residente_id
         WHERE family.id IS NULL)
        THROW 50493, 'FAMILY_COMMUNICATION_CORRECTION_RESIDENT_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.suspensiones_residente s
                ON s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL)
        THROW 50494, 'RESIDENT_SUSPENDED', 1;
END;
GO

/* No se activa ni se apaga nada en el centro reservado de Plataforma; el primer cambio es el número 1 y es un alta; cada uno sigue al anterior, y una baja solo sigue a un alta.
   Aquí FORCESEEK nombra solo el centro: mientras la tabla admita un único módulo (CK_mc_modulo), SQL Server da por sabido el módulo y, si se le exige buscar también por él, no puede preparar la
   consulta (error 8622) y no se guarda ningún cambio. */
ALTER TRIGGER dbo.TR_mc_valid ON dbo.modulos_centro AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id WHERE c.codigo = 'PLATAFORMA')
        THROW 50981, 'CENTER_MODULE_CENTER_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.modulos_centro previous WITH (FORCESEEK (UX_mc_numero (centro_id)))
                 ON previous.centro_id = i.centro_id AND previous.modulo_codigo = i.modulo_codigo AND previous.numero = i.numero - 1
         WHERE (i.numero = 1 AND i.estado_codigo <> 'ACTIVE')
            OR (i.numero > 1 AND (previous.id IS NULL OR (i.estado_codigo = 'DISABLED' AND previous.estado_codigo = 'DISABLED'))))
        THROW 50982, 'CENTER_MODULE_SEQUENCE_INVALID', 1;
END;
GO

COMMIT TRANSACTION;
GO
