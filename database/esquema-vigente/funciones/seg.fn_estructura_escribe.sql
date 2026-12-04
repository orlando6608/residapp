-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.

CREATE FUNCTION seg.fn_estructura_escribe(@centro_id UNIQUEIDENTIFIER, @cuenta_id UNIQUEIDENTIFIER, @perfil_autor NVARCHAR(32))
RETURNS TABLE
WITH SCHEMABINDING
AS
RETURN
    SELECT 1 AS permitido
     WHERE IS_MEMBER(N'db_owner') = 1
        OR EXISTS (
            SELECT 1
              FROM dbo.ambitos_perfil ambito
              JOIN dbo.cuentas cuenta ON cuenta.id = ambito.cuenta_id
             WHERE ambito.id = TRY_CONVERT(UNIQUEIDENTIFIER, SESSION_CONTEXT(N'ambito_perfil_id'))
               AND cuenta.sujeto_externo = CONVERT(NVARCHAR(200), SESSION_CONTEXT(N'sujeto_externo'))
               AND ambito.estado = 'ACTIVE' AND ambito.revocado_en IS NULL
               AND cuenta.estado = 'ACTIVE'
               AND cuenta.id = @cuenta_id
               AND ambito.perfil_codigo = @perfil_autor
               AND (ambito.centro_id = @centro_id OR ambito.perfil_codigo = N'PLATAFORMA'));
GO
