-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.

/* Las etapas de día de una persona: cada una, del primer al último día con presencia seguida (fin nulo si sigue en una unidad de día). Dos intervalos son de la misma etapa si no queda entre
   ellos ningún día completo sin presencia: un traslado entre dos unidades de día, o una baja por la tarde y una reactivación a la mañana siguiente, no la cortan. Todo día de una etapa tiene
   presencia, así que «estaba en una unidad de día el día D» es «D está en una etapa». */
CREATE FUNCTION dbo.fn_etapas_dia(@centro_id UNIQUEIDENTIFIER, @residente_id UNIQUEIDENTIFIER)
RETURNS TABLE
AS
RETURN
    WITH dias AS (
        SELECT primer_dia, ISNULL(ultimo_dia, CONVERT(DATE, '9999-12-31')) AS ultimo FROM dbo.fn_intervalos_dia(@centro_id, @residente_id)),
    previos AS (
        SELECT primer_dia, ultimo, MAX(ultimo) OVER (ORDER BY primer_dia, ultimo ROWS BETWEEN UNBOUNDED PRECEDING AND 1 PRECEDING) AS previo FROM dias),
    islas AS (
        SELECT primer_dia, ultimo, SUM(CASE WHEN previo IS NULL OR DATEDIFF(DAY, previo, primer_dia) > 1 THEN 1 ELSE 0 END)
                                       OVER (ORDER BY primer_dia, ultimo ROWS UNBOUNDED PRECEDING) AS isla
          FROM previos)
    SELECT MIN(primer_dia) AS inicio, NULLIF(MAX(ultimo), CONVERT(DATE, '9999-12-31')) AS fin FROM islas GROUP BY isla;
GO
