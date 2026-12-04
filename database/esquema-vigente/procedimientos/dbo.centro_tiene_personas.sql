-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.

/* 5. «¿Tiene personas el centro?» para la pantalla de Plataforma. Solo devuelve sí o no, nunca cuántas ni de qué tipo (Plataforma no ve a las personas de un centro). Solo lo ejecuta el usuario de la
   aplicación y solo contesta si el ámbito activo de la sesión es de Plataforma; un centro que no existe o el reservado dan error. */
CREATE PROCEDURE dbo.centro_tiene_personas
    @centro_id UNIQUEIDENTIFIER
WITH EXECUTE AS OWNER
AS
BEGIN
    SET NOCOUNT ON;
    IF NOT EXISTS (
        SELECT 1
          FROM dbo.ambitos_perfil ambito
          JOIN dbo.cuentas cuenta ON cuenta.id = ambito.cuenta_id
         WHERE ambito.id = TRY_CONVERT(UNIQUEIDENTIFIER, SESSION_CONTEXT(N'ambito_perfil_id'))
           AND cuenta.sujeto_externo = CONVERT(NVARCHAR(200), SESSION_CONTEXT(N'sujeto_externo'))
           AND ambito.estado = 'ACTIVE' AND ambito.revocado_en IS NULL AND cuenta.estado = 'ACTIVE'
           AND ambito.perfil_codigo = N'PLATAFORMA')
        THROW 51136, 'CENTER_SERVICE_TYPE_FORBIDDEN', 1;
    IF NOT EXISTS (SELECT 1 FROM dbo.centros WHERE id = @centro_id AND codigo <> N'PLATAFORMA')
        THROW 51131, 'CENTER_SERVICE_TYPE_CENTER_INVALID', 1;
    SELECT CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.residentes WITH (READCOMMITTEDLOCK) WHERE centro_id = @centro_id)
                       OR EXISTS (SELECT 1 FROM dbo.familiares WITH (READCOMMITTEDLOCK) WHERE centro_id = @centro_id) THEN 1 ELSE 0 END AS BIT) AS tiene_personas;
END;
GO
