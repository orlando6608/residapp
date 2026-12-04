-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.

/* Quién lee la constancia de las unidades: cada centro todas las suyas; Plataforma solo las que firma Plataforma (Orlando, 2026-12-04). El tipo actual de cada unidad lo sigue viendo en
   dbo.unidades. Repite el cuerpo de fn_centro_o_plataforma (0090) sin llamarla, como las demás funciones de la política. */
CREATE FUNCTION seg.fn_tipo_unidad_visible(@centro_id UNIQUEIDENTIFIER, @perfil_autor NVARCHAR(32))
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
               AND (ambito.centro_id = @centro_id OR (ambito.perfil_codigo = N'PLATAFORMA' AND @perfil_autor = N'PLATAFORMA')));
GO
