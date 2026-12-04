-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.familiares_autorizaciones_cambios (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    vinculo_id UNIQUEIDENTIFIER NOT NULL,
    numero INT NOT NULL,
    estado_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    valida_hasta DATE NULL,
    motivo NVARCHAR(1000) NULL,
    registrado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    registrado_por_perfil NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    registrado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_fac PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_fac_registrado_por FOREIGN KEY (registrado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_fac_vinculo FOREIGN KEY (centro_id, vinculo_id) REFERENCES dbo.residentes_familiares (centro_id, id),
    CONSTRAINT CK_fac_estado CHECK ([estado_codigo]='REVOCADA' OR [estado_codigo]='SUSPENDIDA' OR [estado_codigo]='ACTIVA' OR [estado_codigo]='PENDIENTE'),
    CONSTRAINT CK_fac_motivo CHECK (([estado_codigo]='REVOCADA' OR [estado_codigo]='SUSPENDIDA') AND [motivo] IS NOT NULL AND len(ltrim(rtrim([motivo])))>(0) OR ([estado_codigo]='ACTIVA' OR [estado_codigo]='PENDIENTE') AND [motivo] IS NULL),
    CONSTRAINT CK_fac_numero CHECK ([numero]>(0)),
    CONSTRAINT CK_fac_perfil CHECK ([registrado_por_perfil]='ADMINISTRACION'),
    CONSTRAINT CK_fac_valida_hasta CHECK ([valida_hasta] IS NULL OR [estado_codigo]='ACTIVA')
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_fac_numero ON dbo.familiares_autorizaciones_cambios (vinculo_id, numero);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.familiares_autorizaciones_cambios AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.familiares_autorizaciones_cambios AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.familiares_autorizaciones_cambios;
GO

CREATE TRIGGER dbo.TR_fac_immutable ON dbo.familiares_autorizaciones_cambios INSTEAD OF UPDATE, DELETE AS
    THROW 50404, 'FAMILY_AUTHORIZATION_CHANGE_IMMUTABLE', 1;
GO
/*
 * Interbloqueos dentro de triggers, en una BD recién creada (como la del CI).
 *
 * Con las tablas vacías el plan se compila para recorrer la clave primaria entera aunque haya un índice por la columna que se busca
 * (lección de 0011/0013, «el índice no basta en una BD recién creada»). Un trigger AFTER corre dentro de la transacción de quien escribe, que ya
 * tiene bloqueada la fila recién insertada: si recorre la clave primaria, pide bloqueos compartidos sobre las filas que otra transacción acaba de
 * insertar y esa otra pide los de ésta. SQL Server aborta una (error 1205) y la aplicación lo devuelve como «No disponible». El registro de
 * excepciones del CI (SqlErrorLog) y el grafo de system_health lo localizaron el 12/10/2026 en una BD de CI reproducida en local:
 *
 *  - TR_fac_transition (0022), el LEFT JOIN a la autorización anterior del vínculo: bloqueos de clave sobre PK_fac.
 *  - TR_ea_suspension_guard (0041), la búsqueda de la suspensión abierta del residente: bloqueos sobre PK_spr y PK_ea.
 *
 * WITH (FORCESEEK) obliga a buscar por clave (UX_fac_numero y UX_spr_open / IX_spr_lookup). Los otros cuatro triggers de suspensión de 0041
 * (cierres cotidianos, eventos clínicos, borradores de basal y comunicados) hacen la misma búsqueda y reciben la misma pista. Solo cambia el plan;
 * la lógica, los códigos de error y el orden de los triggers no se tocan.
 */

CREATE TRIGGER dbo.TR_fac_transition ON dbo.familiares_autorizaciones_cambios AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i
        LEFT JOIN dbo.familiares_autorizaciones_cambios previous WITH (FORCESEEK)
               ON previous.vinculo_id = i.vinculo_id AND previous.centro_id = i.centro_id AND previous.numero = i.numero - 1
        CROSS APPLY (SELECT COALESCE(previous.estado_codigo, N'') AS estado) prev  -- sin anterior: '' (evita NULL en el NOT)
        WHERE NOT (
            (i.numero = 1 AND i.estado_codigo = 'PENDIENTE')
            OR (prev.estado = 'PENDIENTE' AND i.estado_codigo IN ('ACTIVA', 'REVOCADA'))
            OR (prev.estado = 'ACTIVA' AND i.estado_codigo IN ('ACTIVA', 'SUSPENDIDA', 'REVOCADA'))
            OR (prev.estado = 'SUSPENDIDA' AND i.estado_codigo IN ('ACTIVA', 'REVOCADA'))))
        THROW 50405, 'FAMILY_AUTHORIZATION_TRANSITION_INVALID', 1;
END;
GO
