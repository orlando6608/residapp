using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Authorization;
using ResidApp.Application.Ports;
using ResidApp.Domain.Baseline;
using ResidApp.Domain.Baseline.Answers;
using ResidApp.Domain.Baseline.Catalogs;
using ResidApp.Shared;

namespace ResidApp.Infrastructure.Persistence;

/// <summary>
/// Traduce signBaselineDraft (db/repositories/baseline-repository.ts) y readBaselineAsClinicalDirection
/// (db/repositories/audit-repository.ts). Tablas/columnas en español desde
/// database/scripts/0002_renombrado_espanol_sqlserver.sql.
/// </summary>
public sealed partial class SqlBaselineRepository(SqlConnectionFactory connections) : IBaselineRepository
{
    private const string BarthelInstrument = "BARTHEL_COMUN_V0_1";

    public async Task<SignBaselineDraftResult> SignDraftAsync(SignBaselineDraftInput input, CancellationToken ct = default)
    {
        var requestHash = SignRequestHash.Of(input);
        using var connection = await connections.OpenAsync(ct);

        var previous = await FindSignIdempotencyAsync(connection, null, input, requestHash, ct);
        if (previous is not null)
        {
            return previous;
        }

        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        try
        {
            await ResidentRegistrationLock.AcquireStillAdmittedAsync(
                connection, transaction, input.ResidentId.Value, input.CenterId.Value, ct);

            var draft = await LoadAuthorizedDraftAsync(connection, transaction, input, ct)
                ?? throw new DomainValidationException("BASELINE_SIGN_NOT_AUTHORIZED");
            if (draft.DraftRevision != input.ExpectedDraftRevision)
            {
                // Cambió después de abrir la confirmación: no se firma lo que no se ha visto.
                throw new DomainValidationException("BASELINE_DRAFT_REVISION_CONFLICT");
            }

            var areas = await LoadAreasAsync(connection, transaction, draft.Id, ct);
            AssertAllAreasComplete(areas);

            var barthelRow = await LoadBarthelAsync(connection, transaction, draft.Id, ct);
            var barthelItems = await LoadBarthelItemsAsync(connection, transaction, barthelRow.Id, ct);
            // La construcción valida completitud/consistencia (BASELINE_BARTHEL_INCOMPLETE si falla).
            _ = new BarthelAssessment(
                barthelRow.AssessmentDate!.Value.ToString("yyyy-MM-dd"), barthelRow.TotalScore!.Value,
                barthelItems.Select(i => new BarthelItem(EnumCode.ParseCode<BarthelItemCode>(i.ItemCode), i.SelectedOptionCode, i.AwardedScore)).ToList());

            var current = await connection.QuerySingleOrDefaultAsync<CurrentRow>(new CommandDefinition("""
                SELECT cb.version_basal_id AS BaselineVersionId, bv.numero_version AS VersionNumber
                  FROM dbo.basales_vigentes_residente cb
                  JOIN dbo.basales_version bv ON bv.id = cb.version_basal_id
                 WHERE cb.centro_id = @CenterId AND cb.residente_id = @ResidentId
                """, new { CenterId = input.CenterId.Value, ResidentId = input.ResidentId.Value }, transaction, cancellationToken: ct));

            var versionNumber = (current?.VersionNumber ?? 0) + 1;
            var versionId = BaselineVersionId.New();
            var barthelVersionId = Guid.NewGuid();
            var occurredAt = DateTimeOffset.UtcNow;
            var result = new SignBaselineDraftResult(versionId, versionNumber);

            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.operaciones_idempotencia (id, cuenta_id, centro_id, accion_codigo, operacion_id, hash_solicitud, estado, creado_en)
                VALUES (@Id, @AccountId, @CenterId, 'BASELINE_SIGN', @OperationId, @RequestHash, 'IN_PROGRESS', @OccurredAt)
                """, new
            {
                Id = Guid.NewGuid(), AccountId = input.AccountId.Value, CenterId = input.CenterId.Value, input.OperationId, RequestHash = requestHash, OccurredAt = occurredAt,
            }, transaction, cancellationToken: ct));

            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.basales_version
                    (id, borrador_origen_id, residente_id, centro_id, creado_en_unidad_id, numero_version, motivo_codigo,
                     fuente_informacion_comun_codigo, fuente_informacion_comun_otro_texto, fecha_informacion_comun,
                     creado_por_cuenta_id, creado_por_perfil, creado_en,
                     firmado_por_cuenta_id, firmado_por_perfil, firmado_en, vigente_desde, operacion_activacion_id)
                VALUES (@VersionId, @DraftId, @ResidentId, @CenterId, @UnitId, @VersionNumber, @ReasonCode,
                     @SourceCode, @SourceOtherText, @InformationDate,
                     @AccountId, @ActiveProfile, @CreatedAt, @AccountId, @ActiveProfile, @OccurredAt, @OccurredAt, @OperationId)
                """, new
            {
                VersionId = versionId.Value, DraftId = draft.Id, ResidentId = draft.ResidentId, CenterId = draft.CenterId,
                UnitId = draft.CreatedInUnitId, VersionNumber = versionNumber, ReasonCode = draft.ReasonCode,
                SourceCode = draft.CommonInformationSourceCode, SourceOtherText = draft.CommonInformationSourceOtherText,
                InformationDate = draft.CommonInformationDate, AccountId = draft.CreatedByAccountId,
                ActiveProfile = draft.CreatedByProfile, CreatedAt = draft.CreatedAt, OccurredAt = occurredAt, input.OperationId,
            }, transaction, cancellationToken: ct));

            foreach (var area in areas)
            {
                await connection.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO dbo.basales_version_areas
                        (id, version_basal_id, residente_id, centro_id, area_codigo, catalogo_version_codigo, respuestas_json,
                         observacion, fuente_informacion_sustituta_codigo, fuente_informacion_sustituta_otro_texto,
                         fecha_informacion_sustituta, registrado_por_cuenta_id, registrado_por_perfil, registrado_en)
                    VALUES (@Id, @VersionId, @ResidentId, @CenterId, @AreaCode, @CatalogVersionCode, @AnswerPayload,
                         @Observation, @SourceOverrideCode, @SourceOverrideOtherText, @DateOverride,
                         @RecordedByAccountId, @RecordedByProfile, @RecordedAt)
                    """, new
                {
                    Id = Guid.NewGuid(), VersionId = versionId.Value, ResidentId = draft.ResidentId, CenterId = draft.CenterId,
                    area.AreaCode, area.CatalogVersionCode, area.AnswerPayload, area.Observation,
                    SourceOverrideCode = area.InformationSourceOverrideCode, SourceOverrideOtherText = area.InformationSourceOverrideOtherText,
                    DateOverride = area.InformationDateOverride, area.RecordedByAccountId, area.RecordedByProfile, area.RecordedAt,
                }, transaction, cancellationToken: ct));
            }

            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.basales_version_barthel
                    (id, version_basal_id, residente_id, centro_id, instrumento_version_codigo, fecha_valoracion, puntuacion_total,
                     registrado_por_cuenta_id, registrado_por_perfil, registrado_en)
                VALUES (@Id, @VersionId, @ResidentId, @CenterId, @Instrument, @AssessmentDate, @TotalScore,
                     @RecordedByAccountId, @RecordedByProfile, @RecordedAt)
                """, new
            {
                Id = barthelVersionId, VersionId = versionId.Value, ResidentId = draft.ResidentId, CenterId = draft.CenterId,
                Instrument = BarthelInstrument, AssessmentDate = barthelRow.AssessmentDate, TotalScore = barthelRow.TotalScore,
                barthelRow.RecordedByAccountId, barthelRow.RecordedByProfile, barthelRow.RecordedAt,
            }, transaction, cancellationToken: ct));

            foreach (var item in barthelItems)
            {
                await connection.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO dbo.basales_version_barthel_items
                        (id, barthel_id, version_basal_id, residente_id, centro_id, instrumento_version_codigo,
                         item_codigo, opcion_seleccionada_codigo, puntuacion_otorgada)
                    VALUES (@Id, @BarthelVersionId, @VersionId, @ResidentId, @CenterId, @Instrument,
                         @ItemCode, @SelectedOptionCode, @AwardedScore)
                    """, new
                {
                    Id = Guid.NewGuid(), BarthelVersionId = barthelVersionId, VersionId = versionId.Value,
                    ResidentId = draft.ResidentId, CenterId = draft.CenterId, Instrument = BarthelInstrument,
                    item.ItemCode, item.SelectedOptionCode, item.AwardedScore,
                }, transaction, cancellationToken: ct));
            }

            if (current is not null)
            {
                await connection.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO dbo.basales_sustituciones (version_anterior_id, version_nueva_id, residente_id, centro_id, sustituido_en)
                    VALUES (@Previous, @New, @ResidentId, @CenterId, @OccurredAt)
                    """, new
                {
                    Previous = current.BaselineVersionId, New = versionId.Value, ResidentId = input.ResidentId.Value, CenterId = input.CenterId.Value, OccurredAt = occurredAt,
                }, transaction, cancellationToken: ct));

                await connection.ExecuteAsync(new CommandDefinition("""
                    UPDATE dbo.basales_vigentes_residente SET version_basal_id = @New, activado_en = @OccurredAt
                     WHERE centro_id = @CenterId AND residente_id = @ResidentId AND version_basal_id = @Previous
                    """, new
                {
                    New = versionId.Value, OccurredAt = occurredAt, CenterId = input.CenterId.Value, ResidentId = input.ResidentId.Value, Previous = current.BaselineVersionId,
                }, transaction, cancellationToken: ct));
            }
            else
            {
                await connection.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO dbo.basales_vigentes_residente (residente_id, centro_id, version_basal_id, activado_en)
                    VALUES (@ResidentId, @CenterId, @VersionId, @OccurredAt)
                    """, new { ResidentId = input.ResidentId.Value, CenterId = input.CenterId.Value, VersionId = versionId.Value, OccurredAt = occurredAt },
                    transaction, cancellationToken: ct));
            }

            // Concurrencia optimista: el TS original solo comprueba la revisión en el SELECT inicial (ver
            // Riesgos del plan — ventana TOCTOU teórica). Aquí se exige además RowsAffected==1 en el propio
            // UPDATE de cierre, dentro de la misma transacción: corrección deliberada, no solo un puerto fiel.
            var closedRows = await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.basales_borrador
                   SET estado = 'SIGNED', actualizado_por_cuenta_id = @AccountId, actualizado_por_perfil = @ActiveProfile, actualizado_en = @OccurredAt
                 WHERE id = @DraftId AND estado = 'ACTIVE' AND revision_borrador = @ExpectedDraftRevision
                """, new
            {
                AccountId = input.AccountId.Value, ActiveProfile = input.ActiveProfile.ToCode(), OccurredAt = occurredAt,
                DraftId = draft.Id, input.ExpectedDraftRevision,
            }, transaction, cancellationToken: ct));
            if (closedRows != 1)
            {
                throw new DomainValidationException("BASELINE_DRAFT_REVISION_CONFLICT");
            }

            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.eventos_auditoria (id, cuenta_id, perfil_activo, centro_id, unidad_id, residente_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
                VALUES (@Id, @AccountId, @ActiveProfile, @CenterId, @UnitId, @ResidentId, 'BASELINE_VERSION', @VersionId, 'BASELINE_SIGN', @OccurredAt)
                """, new
            {
                Id = Guid.NewGuid(), AccountId = input.AccountId.Value, ActiveProfile = input.ActiveProfile.ToCode(),
                CenterId = input.CenterId.Value, UnitId = input.UnitId.Value, ResidentId = input.ResidentId.Value, VersionId = versionId.Value, OccurredAt = occurredAt,
            }, transaction, cancellationToken: ct));

            var resultJson = JsonSerializer.Serialize(result, ResidAppJson.Options);
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.operaciones_idempotencia
                   SET estado = 'SUCCEEDED', recurso_resultado_id = @VersionId, resultado_json = @ResultJson, completado_en = @OccurredAt
                 WHERE cuenta_id = @AccountId AND accion_codigo = 'BASELINE_SIGN'
                   AND operacion_id = @OperationId AND hash_solicitud = @RequestHash AND estado = 'IN_PROGRESS'
                """, new
            {
                VersionId = versionId.Value, ResultJson = resultJson, OccurredAt = occurredAt,
                AccountId = input.AccountId.Value, input.OperationId, RequestHash = requestHash,
            }, transaction, cancellationToken: ct));

            transaction.Commit();
            return result;
        }
        catch
        {
            transaction.Rollback();
            var recovered = await FindSignIdempotencyAsync(connection, null, input, requestHash, ct);
            if (recovered is not null)
            {
                return recovered;
            }
            throw;
        }
    }

    /// <summary>Envuelve la lectura auditada de Dirección Clínica en el mismo patrón de idempotencia que
    /// CreateWithInitialLocationAsync/SignDraftAsync: sin esto, un reintento desde una tablet con
    /// cobertura inestable duplicaba la fila de auditoría (dbo.operaciones_idempotencia ya reservaba
    /// 'CLINICAL_DETAIL_READ' como accion_codigo válido sin que nada lo usara). Ver
    /// docs/decisiones-arquitectura/directrices-pwa-movil.md, punto 4. Repetirla (recargar, volver, otra parte de una línea temporal
    /// larga) es la misma consulta y no deja otra fila; como quien llama vuelve a leer el contenido de ahora, solo vale con su declaración vigente.</summary>
    public async Task<IReadOnlyList<AuditedBaselineHeader>> ReadAsClinicalDirectionAsync(
        ClinicalDirectionReadInput input, CancellationToken ct = default)
    {
        var requestHash = ReadRequestHash.Of(input, DeclarationOf(input));
        using var connection = await connections.OpenAsync(ct);

        if (await FindReadIdempotencyAsync(connection, input, requestHash, ct) is { } previous)
        {
            if (!previous.DeclarationActive)
            {
                throw new DomainValidationException("CLINICAL_ACCESS_DECLARATION_INVALID");
            }
            // La fila de un basal es la de su versión. Si el vigente no está entre las que dejó esta consulta, se ha firmado después: ni se enseña sin su fila
            // ni se da por vigente el de antes, o por no firmado. Hay que consultar de nuevo.
            if (input.ResourceType is ClinicalResourceType.BaselineCurrent or ClinicalResourceType.BaselineHistory
                && previous.CurrentBaselineId is { } currentId && previous.Headers.All(header => header.Id.Value != currentId))
            {
                throw new DomainValidationException("CLINICAL_DETAIL_READ_NOT_FOUND");
            }
            return previous.Headers;
        }
        if (input.RepeatOnly)
        {
            throw new DomainValidationException("CLINICAL_DETAIL_READ_NOT_FOUND");
        }

        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        try
        {
            var occurredAt = DateTimeOffset.UtcNow;

            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.operaciones_idempotencia (id, cuenta_id, centro_id, accion_codigo, operacion_id, hash_solicitud, estado, creado_en)
                VALUES (@Id, @AccountId, @CenterId, 'CLINICAL_DETAIL_READ', @OperationId, @RequestHash, 'IN_PROGRESS', @OccurredAt)
                """, new
            {
                Id = Guid.NewGuid(), AccountId = input.AccountId.Value, CenterId = input.CenterId.Value, input.OperationId, RequestHash = requestHash, OccurredAt = occurredAt,
            }, transaction, cancellationToken: ct));

            var isCurrent = input.ResourceType == ClinicalResourceType.BaselineCurrent;
            // DIR-06/DIR-07: la línea temporal y el historial de eventos cerrados son del residente entero. Se audita el residente
            // (una fila) y no se devuelve ninguna cabecera de basal: la lista vacía es también lo que guarda la idempotencia, y quien
            // llama entrega el contenido solo si esta lectura terminó sin error, es decir, con la auditoría ya escrita.
            var isResidentLevel = input.ResourceType is ClinicalResourceType.ResidentTimeline or ClinicalResourceType.ClosedEventsHistory
                or ClinicalResourceType.AssessmentAmendments or ClinicalResourceType.ClinicalTraceability
                or ClinicalResourceType.ReferralReports;
            // "current" es palabra reservada en T-SQL (sintaxis de cursores FOR UPDATE OF ... CURRENT OF);
            // usarla como alias de tabla rompe el parser ("Incorrect syntax near the keyword 'current'"),
            // descubierto al ejercitar por primera vez BASELINE_CURRENT con un basal realmente firmado. Se
            // usa "cur", mismo alias seguro que ya usa ReadCurrentSummaryAsync más abajo en este archivo.
            var resourceSql = isResidentLevel
                ? "SELECT @ResidentId AS id"
                : isCurrent
                ? "SELECT version.id FROM dbo.basales_vigentes_residente cur JOIN dbo.basales_version version ON version.id = cur.version_basal_id WHERE cur.centro_id = @CenterId AND cur.residente_id = @ResidentId"
                : "SELECT version.id FROM dbo.basales_version version WHERE version.centro_id = @CenterId AND version.residente_id = @ResidentId";
            var finalSelect = isResidentLevel
                ? """
                  SELECT TOP (0) version.id AS Id, version.numero_version AS VersionNumber, version.motivo_codigo AS ReasonCode, version.firmado_en AS SignedAt
                    FROM dbo.basales_version version
                  """
                : isCurrent
                ? """
                  SELECT version.id AS Id, version.numero_version AS VersionNumber, version.motivo_codigo AS ReasonCode, version.firmado_en AS SignedAt
                    FROM dbo.basales_vigentes_residente cur
                    JOIN dbo.basales_version version ON version.id = cur.version_basal_id
                    JOIN @AuditedResourceIds audited ON audited.ResourceId = version.id
                   WHERE cur.centro_id = @CenterId AND cur.residente_id = @ResidentId
                  """
                : """
                  SELECT version.id AS Id, version.numero_version AS VersionNumber, version.motivo_codigo AS ReasonCode, version.firmado_en AS SignedAt
                    FROM dbo.basales_version version
                    JOIN @AuditedResourceIds audited ON audited.ResourceId = version.id
                   WHERE version.centro_id = @CenterId AND version.residente_id = @ResidentId
                   ORDER BY version.numero_version DESC
                  """;

            // Patrón "auditoría o nada": el SELECT final solo ve resource_id que ESTE INSERT acaba de
            // auditar (capturado vía OUTPUT en una tabla variable), dentro de la misma transacción. Si el
            // EXISTS de autorización no matchea, se aborta antes de auditar nada y sin distinguir un residente
            // ajeno de uno inexistente (tenga o no basal), igual que el original. A diferencia del
            // original, un lector autorizado sobre un residente sin ningún basal firmado recibe una lista vacía
            // (sin auditoría: no se ha leído contenido clínico), para que la pantalla diga que no hay basal en
            // vez de denegar; a este repositorio solo se llega tras la autorización completa en C#.
            var sql = $"""
                DECLARE @AuditedResourceIds TABLE (ResourceId UNIQUEIDENTIFIER PRIMARY KEY);

                DECLARE @Authorized BIT = CASE WHEN EXISTS (
                    SELECT 1 FROM dbo.cuentas account
                    JOIN dbo.ambitos_perfil profile ON profile.cuenta_id = account.id AND profile.centro_id = @CenterId
                         AND profile.id = @ProfileScopeId
                         AND profile.perfil_codigo = 'DIRECCION_CLINICA' AND profile.estado = 'ACTIVE'
                    JOIN dbo.ambitos_perfil_unidad unit_scope ON unit_scope.ambito_perfil_id = profile.id
                         AND unit_scope.centro_id = profile.centro_id AND unit_scope.unidad_id = @UnitId AND unit_scope.revocado_en IS NULL
                    JOIN dbo.permisos_perfil permission ON permission.ambito_perfil_id = profile.id
                         AND permission.centro_id = profile.centro_id AND permission.permiso_codigo = 'CLINICAL_DETAIL_READ'
                         AND permission.revocado_en IS NULL
                    JOIN dbo.residentes resident ON resident.id = @ResidentId AND resident.centro_id = profile.centro_id AND resident.estado = 'ACTIVE'
                    JOIN dbo.intervalos_ubicacion_residente location ON location.residente_id = resident.id
                         AND location.centro_id = resident.centro_id AND location.unidad_id = unit_scope.unidad_id AND location.vigente_hasta IS NULL
                   WHERE account.id = @AccountId AND account.estado = 'ACTIVE'
                ) THEN 1 ELSE 0 END;

                IF @Authorized = 0
                    THROW 51000, 'CLINICAL_DETAIL_READ_NOT_AUTHORIZED', 1;

                -- La declaración de acceso (CJ, 2026-10-06): se reutiliza una vigente de esta cuenta, ámbito y residente
                -- (su finalidad y su justificación son las que se auditan) o se crea una nueva, y entonces termina las que
                -- hubiera abiertas (otro residente). Nunca sustituye a la autorización de arriba ni a la auditoría de abajo.
                DECLARE @Purpose NVARCHAR(32) = @NewPurpose;
                DECLARE @Justification NVARCHAR(300) = @NewJustification;
                IF @ReuseDeclarationId IS NOT NULL
                BEGIN
                    SELECT @Purpose = declaration.proposito_codigo, @Justification = declaration.justificacion
                      FROM dbo.declaraciones_acceso_clinico declaration
                     WHERE declaration.id = @ReuseDeclarationId AND declaration.cuenta_id = @AccountId
                       AND declaration.ambito_perfil_id = @ProfileScopeId AND declaration.residente_id = @ResidentId
                       AND declaration.terminada_en IS NULL AND declaration.caduca_en > SYSUTCDATETIME();
                    IF @@ROWCOUNT = 0
                        THROW 51002, 'CLINICAL_ACCESS_DECLARATION_INVALID', 1;
                END
                ELSE
                BEGIN
                    UPDATE dbo.declaraciones_acceso_clinico SET terminada_en = SYSUTCDATETIME()
                     WHERE cuenta_id = @AccountId AND terminada_en IS NULL AND caduca_en > SYSUTCDATETIME();
                    INSERT INTO dbo.declaraciones_acceso_clinico
                        (id, centro_id, cuenta_id, ambito_perfil_id, residente_id, proposito_codigo, justificacion, creada_en, caduca_en)
                    VALUES (@OperationId, @CenterId, @AccountId, @ProfileScopeId, @ResidentId, @Purpose, @Justification,
                            SYSUTCDATETIME(), DATEADD(MINUTE, @DeclarationMinutes, SYSUTCDATETIME()));
                END

                INSERT INTO dbo.eventos_auditoria
                    (id, cuenta_id, perfil_activo, centro_id, unidad_id, residente_id, tipo_recurso, recurso_id, accion_codigo, proposito_codigo,
                     justificacion, ocurrido_en)
                OUTPUT inserted.recurso_id INTO @AuditedResourceIds
                SELECT NEWID(), @AccountId, 'DIRECCION_CLINICA', @CenterId, @UnitId, @ResidentId, @ResourceType, resource.id,
                       'CLINICAL_DETAIL_READ', @Purpose, @Justification, @OccurredAt
                  FROM ({resourceSql}) resource;

                {finalSelect}
                """;

            var parameters = new
            {
                AccountId = input.AccountId.Value, CenterId = input.CenterId.Value, UnitId = input.UnitId.Value, ResidentId = input.ResidentId.Value,
                ResourceType = input.ResourceType.ToCode(), OccurredAt = occurredAt,
                ProfileScopeId = input.ProfileScopeId, OperationId = input.OperationId, ReuseDeclarationId = input.ReuseDeclarationId,
                NewPurpose = input.Purpose.ToCode(), NewJustification = input.Justification, DeclarationMinutes = input.DeclarationMinutes,
            };
            var headers = (await connection.QueryAsync<AuditedHeaderRow>(
                new CommandDefinition(sql, parameters, transaction, cancellationToken: ct)))
                .Select(row => new AuditedBaselineHeader(
                    BaselineVersionId.From(row.Id), row.VersionNumber, EnumCode.ParseCode<BaselineReason>(row.ReasonCode),
                    new DateTimeOffset(row.SignedAt, TimeSpan.Zero)))
                .ToList();

            var resultJson = JsonSerializer.Serialize(headers, ResidAppJson.Options);
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.operaciones_idempotencia
                   SET estado = 'SUCCEEDED', recurso_resultado_id = @ResidentId, resultado_json = @ResultJson, completado_en = @OccurredAt
                 WHERE cuenta_id = @AccountId AND accion_codigo = 'CLINICAL_DETAIL_READ'
                   AND operacion_id = @OperationId AND hash_solicitud = @RequestHash AND estado = 'IN_PROGRESS'
                """, new
            {
                ResidentId = input.ResidentId.Value, ResultJson = resultJson, OccurredAt = occurredAt,
                AccountId = input.AccountId.Value, input.OperationId, RequestHash = requestHash,
            }, transaction, cancellationToken: ct));

            transaction.Commit();
            return headers;
        }
        catch
        {
            transaction.Rollback();
            // Dos envíos a la vez: el otro acaba de terminar y su lectura vale para este.
            if (await FindReadIdempotencyAsync(connection, input, requestHash, ct) is { DeclarationActive: true } recovered)
            {
                return recovered.Headers;
            }
            throw;
        }
    }

    public async Task<ClinicalAccessDeclaration?> FindActiveAccessDeclarationAsync(
        string externalSubject, Guid declarationId, Guid profileScopeId, ResidentId residentId, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        var row = await connection.QuerySingleOrDefaultAsync<DeclarationRow>(new CommandDefinition("""
            SELECT declaration.id AS Id, declaration.proposito_codigo AS PurposeCode, declaration.justificacion AS Justification,
                   declaration.caduca_en AS ExpiresAt
              FROM dbo.declaraciones_acceso_clinico declaration
              JOIN dbo.cuentas account ON account.id = declaration.cuenta_id
             WHERE declaration.id = @DeclarationId AND account.sujeto_externo = @ExternalSubject AND account.estado = 'ACTIVE'
               AND declaration.ambito_perfil_id = @ProfileScopeId AND declaration.residente_id = @ResidentId
               AND declaration.terminada_en IS NULL AND declaration.caduca_en > SYSUTCDATETIME()
            """, new { DeclarationId = declarationId, ExternalSubject = externalSubject, ProfileScopeId = profileScopeId, ResidentId = residentId.Value },
            cancellationToken: ct));
        return row is null
            ? null
            : new ClinicalAccessDeclaration(
                row.Id, EnumCode.ParseCode<ClinicalDetailAccessPurpose>(row.PurposeCode), row.Justification,
                new DateTimeOffset(row.ExpiresAt, TimeSpan.Zero));
    }

    public async Task EndAccessDeclarationsAsync(string externalSubject, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE declaration SET terminada_en = SYSUTCDATETIME()
              FROM dbo.declaraciones_acceso_clinico declaration
              JOIN dbo.cuentas account ON account.id = declaration.cuenta_id
             WHERE account.sujeto_externo = @ExternalSubject AND declaration.terminada_en IS NULL AND declaration.caduca_en > SYSUTCDATETIME()
            """, new { ExternalSubject = externalSubject }, cancellationToken: ct));
        // Las peticiones del historial tras un traslado (0077) acaban igual: al cambiar de ámbito y al cerrar sesión.
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE declaration SET terminada_en = SYSUTCDATETIME()
              FROM dbo.declaraciones_historial_traslado declaration
              JOIN dbo.cuentas account ON account.id = declaration.cuenta_id
             WHERE account.sujeto_externo = @ExternalSubject AND declaration.terminada_en IS NULL AND declaration.caduca_en > SYSUTCDATETIME()
            """, new { ExternalSubject = externalSubject }, cancellationToken: ct));
    }

    private sealed record DeclarationRow(Guid Id, string PurposeCode, string Justification, DateTime ExpiresAt);

    /// <summary>Traduce AUX-03/ENF-20/MED-21: lectura resumida del basal vigente, sin auditoría (a
    /// diferencia de ReadAsClinicalDirectionAsync) porque ResidentBaselinePolicy.AuthorizeBaselineCurrentRead
    /// ya lo permite a Auxiliar/Enfermería/Medicina sin esa obligación. Reutiliza BaselineAreaAnswerReader
    /// (el mismo parser que valida el borrador al firmar) para devolver cada área ya tipada, nunca el
    /// Barthel detallado por ítem.</summary>
    public async Task<DraftCancelledNotice?> FindDraftCancelledByTransferAsync(DraftCancelledNoticeInput input, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        // Solo los borradores que creó esta cuenta y que canceló otra persona al trasladar al residente o porque desde esta cuenta ya no se podía firmar (0138):
        // quien cancela ya ve el aviso en el momento.
        // Since va como datetime2: con el tipo datetime por defecto de Dapper se redondea a 3,3 ms y el borde exacto del plazo fallaría.
        var noticeParameters = new DynamicParameters();
        noticeParameters.Add("ResidentId", input.ResidentId.Value);
        noticeParameters.Add("CenterId", input.CenterId.Value);
        noticeParameters.Add("AccountId", input.AccountId.Value);
        noticeParameters.Add("Since", input.Since.UtcDateTime, DbType.DateTime2);
        var cancelled = await connection.QuerySingleOrDefaultAsync<CancelledNoticeRow>(new CommandDefinition("""
            SELECT TOP (1) cancelado_en AS CancelledAt, cancelado_por_creador_ausente AS CreatorAbsent
              FROM dbo.basales_borrador
             WHERE residente_id = @ResidentId AND centro_id = @CenterId AND creado_por_cuenta_id = @AccountId
               AND estado = 'CANCELLED' AND (cancelado_por_traslado_id IS NOT NULL OR cancelado_por_creador_ausente = 1)
               AND cancelado_por_cuenta_id <> creado_por_cuenta_id AND cancelado_en >= @Since
             ORDER BY cancelado_en DESC
            """, noticeParameters,
            cancellationToken: ct));
        return cancelled is null
            ? null
            : new DraftCancelledNotice(new DateTimeOffset(DateTime.SpecifyKind(cancelled.CancelledAt, DateTimeKind.Utc)), cancelled.CreatorAbsent);
    }

    public async Task<CurrentBaselineSummary?> ReadCurrentSummaryAsync(
        ReadCurrentBaselineSummaryInput input, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);

        var version = await connection.QuerySingleOrDefaultAsync<CurrentVersionRow>(new CommandDefinition("""
            SELECT v.id AS Id, v.numero_version AS VersionNumber, v.motivo_codigo AS ReasonCode, v.firmado_en AS SignedAt
              FROM dbo.basales_vigentes_residente cur
              JOIN dbo.basales_version v ON v.id = cur.version_basal_id AND v.residente_id = cur.residente_id AND v.centro_id = cur.centro_id
             WHERE cur.residente_id = @ResidentId AND cur.centro_id = @CenterId
            """, new { ResidentId = input.ResidentId.Value, CenterId = input.CenterId.Value }, cancellationToken: ct));
        if (version is null)
        {
            return null;
        }

        var areas = await ReadVersionAreasAsync(connection, version.Id, ct);

        var barthelTotal = await connection.QuerySingleAsync<int>(new CommandDefinition("""
            SELECT puntuacion_total FROM dbo.basales_version_barthel WHERE version_basal_id = @VersionId
            """, new { VersionId = version.Id }, cancellationToken: ct));

        return new CurrentBaselineSummary(
            BaselineVersionId.From(version.Id), version.VersionNumber, EnumCode.ParseCode<BaselineReason>(version.ReasonCode),
            new DateTimeOffset(version.SignedAt, TimeSpan.Zero), areas, barthelTotal);
    }

    /// <summary>ENF-24: versiones firmadas del residente, de la más reciente a la más antigua, con la vigente
    /// marcada y la versión a la que sustituyó cada una. Ya autorizada (BaselineHistoryRead de Enfermería o
    /// Medicina, sin obligación de auditoría).</summary>
    public async Task<IReadOnlyList<BaselineHistoryEntry>> ReadHistoryAsync(
        ReadCurrentBaselineSummaryInput input, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        var rows = await connection.QueryAsync<HistoryRow>(new CommandDefinition("""
            SELECT v.numero_version AS VersionNumber, v.motivo_codigo AS ReasonCode, v.firmado_por_perfil AS SignedByProfile,
                   v.firmado_en AS SignedAt, b.puntuacion_total AS BarthelTotal,
                   CAST(CASE WHEN cur.version_basal_id IS NULL THEN 0 ELSE 1 END AS BIT) AS IsCurrent,
                   previous.numero_version AS ReplacesVersionNumber
              FROM dbo.basales_version v
              JOIN dbo.basales_version_barthel b ON b.version_basal_id = v.id
              LEFT JOIN dbo.basales_vigentes_residente cur ON cur.version_basal_id = v.id
              LEFT JOIN dbo.basales_sustituciones replacement ON replacement.version_nueva_id = v.id
              LEFT JOIN dbo.basales_version previous ON previous.id = replacement.version_anterior_id
             WHERE v.residente_id = @ResidentId AND v.centro_id = @CenterId
             ORDER BY v.numero_version DESC
            """, new { ResidentId = input.ResidentId.Value, CenterId = input.CenterId.Value }, cancellationToken: ct));
        var confirmations = (await connection.QueryAsync<(int VersionNumber, DateTime At)>(new CommandDefinition("""
                SELECT v.numero_version, c.confirmado_en
                  FROM dbo.basales_confirmaciones c JOIN dbo.basales_version v ON v.id = c.version_basal_id
                 WHERE c.residente_id = @ResidentId AND c.centro_id = @CenterId
                 ORDER BY c.confirmado_en DESC
                """, new { ResidentId = input.ResidentId.Value, CenterId = input.CenterId.Value }, cancellationToken: ct)))
            .ToLookup(c => c.VersionNumber, c => new DateTimeOffset(c.At, TimeSpan.Zero));
        return rows.Select(r => new BaselineHistoryEntry(
            r.VersionNumber, EnumCode.ParseCode<BaselineReason>(r.ReasonCode), EnumCode.ParseCode<SystemProfile>(r.SignedByProfile),
            new DateTimeOffset(r.SignedAt, TimeSpan.Zero), r.BarthelTotal, r.IsCurrent, r.ReplacesVersionNumber, [.. confirmations[r.VersionNumber]])).ToList();
    }

    /// <summary>ENF-24: el contenido de una versión firmada (vigente o histórica) por su número, con la misma cabecera
    /// que ReadHistoryAsync, las nueve áreas y los diez ítems del Barthel en el orden del formulario. Null si el
    /// residente no tiene esa versión. Ya autorizada, igual que ReadHistoryAsync.</summary>
    public async Task<BaselineVersionDetail?> ReadVersionAsync(
        ReadCurrentBaselineSummaryInput input, int versionNumber, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        var version = await connection.QuerySingleOrDefaultAsync<VersionRow>(new CommandDefinition("""
            SELECT v.id AS Id, v.numero_version AS VersionNumber, v.motivo_codigo AS ReasonCode, v.firmado_por_perfil AS SignedByProfile,
                   v.firmado_en AS SignedAt, b.puntuacion_total AS BarthelTotal,
                   CAST(CASE WHEN cur.version_basal_id IS NULL THEN 0 ELSE 1 END AS BIT) AS IsCurrent,
                   previous.numero_version AS ReplacesVersionNumber,
                   v.fuente_informacion_comun_codigo AS InformationSourceCode, v.fuente_informacion_comun_otro_texto AS InformationSourceOtherText,
                   v.fecha_informacion_comun AS InformationDate, b.fecha_valoracion AS BarthelDate,
                   b.registrado_por_perfil AS BarthelRecordedByProfile, b.registrado_en AS BarthelRecordedAt
              FROM dbo.basales_version v
              JOIN dbo.basales_version_barthel b ON b.version_basal_id = v.id
              LEFT JOIN dbo.basales_vigentes_residente cur ON cur.version_basal_id = v.id
              LEFT JOIN dbo.basales_sustituciones replacement ON replacement.version_nueva_id = v.id
              LEFT JOIN dbo.basales_version previous ON previous.id = replacement.version_anterior_id
             WHERE v.residente_id = @ResidentId AND v.centro_id = @CenterId AND v.numero_version = @VersionNumber
            """, new { ResidentId = input.ResidentId.Value, CenterId = input.CenterId.Value, VersionNumber = versionNumber },
            cancellationToken: ct));
        if (version is null)
        {
            return null;
        }

        var areas = await ReadVersionAreasAsync(connection, version.Id, ct);
        var barthelItems = (await connection.QueryAsync<BarthelItemRow>(new CommandDefinition("""
                SELECT item_codigo AS ItemCode, opcion_seleccionada_codigo AS SelectedOptionCode, puntuacion_otorgada AS AwardedScore
                  FROM dbo.basales_version_barthel_items WHERE version_basal_id = @VersionId
                """, new { VersionId = version.Id }, cancellationToken: ct)))
            .Select(i => new BarthelItem(EnumCode.ParseCode<BarthelItemCode>(i.ItemCode), i.SelectedOptionCode, i.AwardedScore))
            .OrderBy(i => i.ItemCode)
            .ToList();

        return new BaselineVersionDetail(
            new BaselineHistoryEntry(
                version.VersionNumber, EnumCode.ParseCode<BaselineReason>(version.ReasonCode),
                EnumCode.ParseCode<SystemProfile>(version.SignedByProfile), new DateTimeOffset(version.SignedAt, TimeSpan.Zero),
                version.BarthelTotal, version.IsCurrent, version.ReplacesVersionNumber),
            EnumCode.ParseCode<InformationSourceCode>(version.InformationSourceCode), version.InformationSourceOtherText,
            DateOnly.FromDateTime(version.InformationDate), areas, DateOnly.FromDateTime(version.BarthelDate), barthelItems,
            Authorship(version.BarthelRecordedByProfile, version.BarthelRecordedAt));
    }

    /// <summary>Las nueve áreas de una versión firmada, ya tipadas con BaselineAreaAnswerReader (el mismo parser que
    /// valida el borrador al firmar).</summary>
    private static async Task<IReadOnlyList<BaselineAreaSummary>> ReadVersionAreasAsync(IDbConnection connection, Guid versionId, CancellationToken ct) =>
        (await connection.QueryAsync<CurrentAreaRow>(new CommandDefinition("""
            SELECT area_codigo AS AreaCode, respuestas_json AS AnswerPayload, observacion AS Observation,
                   fuente_informacion_sustituta_codigo AS InformationSourceOverrideCode,
                   fuente_informacion_sustituta_otro_texto AS InformationSourceOverrideOtherText,
                   fecha_informacion_sustituta AS InformationDateOverride, registrado_por_perfil AS RecordedByProfile, registrado_en AS RecordedAt
              FROM dbo.basales_version_areas WHERE version_basal_id = @VersionId ORDER BY area_codigo
            """, new { VersionId = versionId }, cancellationToken: ct)))
            .Select(area => new BaselineAreaSummary(
                EnumCode.ParseCode<BaselineArea>(area.AreaCode),
                BaselineAreaAnswerReader.Parse(EnumCode.ParseCode<BaselineArea>(area.AreaCode), area.AnswerPayload),
                area.Observation,
                CopiedInformation(area.InformationSourceOverrideCode, area.InformationSourceOverrideOtherText, area.InformationDateOverride),
                Authorship(area.RecordedByProfile, area.RecordedAt)))
            .ToList();

    private static BaselineRecordedBy Authorship(string profileCode, DateTime recordedAt) =>
        new(EnumCode.ParseCode<SystemProfile>(profileCode), new DateTimeOffset(recordedAt, TimeSpan.Zero));

    private static CopiedBaselineInformation? CopiedInformation(string? sourceCode, string? sourceOtherText, DateTime? date) =>
        sourceCode is null || date is null
            ? null
            : new CopiedBaselineInformation(EnumCode.ParseCode<InformationSourceCode>(sourceCode), sourceOtherText, DateOnly.FromDateTime(date.Value));

    /// <summary>Traduce ENF-19/ENF-20 "crear borrador": comprueba primero, en aplicación, que no exista ya
    /// un borrador activo para el residente (UX_bd_active es la defensa en profundidad si esta
    /// comprobación se saltara) e inserta el borrador con los campos comunes de versión ya completos. Si el
    /// residente tiene basal vigente, el borrador empieza con una copia (CopyCurrentVersionAsync).</summary>
    public async Task<CreateBaselineDraftResult> CreateDraftAsync(CreateBaselineDraftInput input, CancellationToken ct = default)
    {
        var requestHash = CreateDraftRequestHash.Of(input);
        using var connection = await connections.OpenAsync(ct);

        var previous = await FindCreateDraftIdempotencyAsync(connection, null, input.AccountId.Value, input.OperationId, requestHash, ct);
        if (previous is not null)
        {
            return previous;
        }

        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        try
        {
            // Sin esto, un traslado a la vez dejaba el borrador en la unidad antigua: no se podía firmar ni empezar otro.
            await ResidentRegistrationLock.AcquireAsync(
                connection, transaction, input.ResidentId.Value, input.CenterId.Value, input.UnitId.Value, ct);

            var alreadyActive = await connection.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition("""
                SELECT id FROM dbo.basales_borrador WHERE residente_id = @ResidentId AND centro_id = @CenterId AND estado = 'ACTIVE'
                """, new { ResidentId = input.ResidentId.Value, CenterId = input.CenterId.Value }, transaction, cancellationToken: ct));
            if (alreadyActive is not null)
            {
                throw new DomainValidationException("BASELINE_DRAFT_ALREADY_ACTIVE");
            }

            // El permiso se ha comprobado según el motivo: «Alta» sobre un basal ya firmado sería reevaluarlo con el permiso del primero.
            var hasCurrent = await connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
                SELECT CAST(COUNT(*) AS BIT) FROM dbo.basales_vigentes_residente WHERE residente_id = @ResidentId AND centro_id = @CenterId
                """, new { ResidentId = input.ResidentId.Value, CenterId = input.CenterId.Value }, transaction, cancellationToken: ct));
            if (hasCurrent == (input.ReasonCode == BaselineReason.Alta))
            {
                throw new DomainValidationException("BASELINE_DRAFT_REASON_MISMATCH");
            }

            var occurredAt = DateTimeOffset.UtcNow;
            var draftId = BaselineDraftId.New();
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.operaciones_idempotencia (id, cuenta_id, centro_id, accion_codigo, operacion_id, hash_solicitud, estado, creado_en)
                VALUES (@Id, @AccountId, @CenterId, 'BASELINE_DRAFT_CREATE', @OperationId, @RequestHash, 'IN_PROGRESS', @OccurredAt)
                """, new
            {
                Id = Guid.NewGuid(), AccountId = input.AccountId.Value, CenterId = input.CenterId.Value, input.OperationId, RequestHash = requestHash, OccurredAt = occurredAt,
            }, transaction, cancellationToken: ct));

            var activeProfileCode = input.ActiveProfile.ToCode();
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.basales_borrador
                    (id, residente_id, centro_id, creado_en_unidad_id, estado, motivo_codigo, fuente_informacion_comun_codigo,
                     fuente_informacion_comun_otro_texto, fecha_informacion_comun, creado_por_cuenta_id, creado_por_perfil, creado_en,
                     actualizado_por_cuenta_id, actualizado_por_perfil, actualizado_en, revision_borrador)
                VALUES (@DraftId, @ResidentId, @CenterId, @UnitId, 'ACTIVE', @ReasonCode, @SourceCode,
                     @SourceOtherText, @InformationDate, @AccountId, @ActiveProfile, @OccurredAt,
                     @AccountId, @ActiveProfile, @OccurredAt, 1)
                """, new
            {
                DraftId = draftId.Value, ResidentId = input.ResidentId.Value, CenterId = input.CenterId.Value, UnitId = input.UnitId.Value,
                ReasonCode = input.ReasonCode.ToCode(), SourceCode = input.CommonInformationSourceCode.ToCode(),
                SourceOtherText = input.CommonInformationSourceOtherText, InformationDate = input.CommonInformationDate,
                AccountId = input.AccountId.Value, ActiveProfile = activeProfileCode, OccurredAt = occurredAt,
            }, transaction, cancellationToken: ct));

            var copiedFrom = await CopyCurrentVersionAsync(connection, transaction, draftId, input.ResidentId, input.CenterId, ct);
            var result = new CreateBaselineDraftResult(draftId, 1, copiedFrom);

            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.eventos_auditoria (id, cuenta_id, perfil_activo, centro_id, unidad_id, residente_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
                VALUES (@Id, @AccountId, @ActiveProfile, @CenterId, @UnitId, @ResidentId, 'BASELINE_DRAFT', @DraftId, 'BASELINE_DRAFT_CREATE', @OccurredAt)
                """, new
            {
                Id = Guid.NewGuid(), AccountId = input.AccountId.Value, ActiveProfile = activeProfileCode, CenterId = input.CenterId.Value,
                UnitId = input.UnitId.Value, ResidentId = input.ResidentId.Value, DraftId = draftId.Value, OccurredAt = occurredAt,
            }, transaction, cancellationToken: ct));

            var resultJson = JsonSerializer.Serialize(result, ResidAppJson.Options);
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.operaciones_idempotencia
                   SET estado = 'SUCCEEDED', recurso_resultado_id = @DraftId, resultado_json = @ResultJson, completado_en = @OccurredAt
                 WHERE cuenta_id = @AccountId AND accion_codigo = 'BASELINE_DRAFT_CREATE'
                   AND operacion_id = @OperationId AND hash_solicitud = @RequestHash AND estado = 'IN_PROGRESS'
                """, new
            {
                DraftId = draftId.Value, ResultJson = resultJson, OccurredAt = occurredAt,
                AccountId = input.AccountId.Value, input.OperationId, RequestHash = requestHash,
            }, transaction, cancellationToken: ct));

            transaction.Commit();
            return result;
        }
        catch
        {
            transaction.Rollback();
            var recovered = await FindCreateDraftIdempotencyAsync(connection, null, input.AccountId.Value, input.OperationId, requestHash, ct);
            if (recovered is not null)
            {
                return recovered;
            }
            throw;
        }
    }

    /// <summary>CJ (2026-12-17): la reevaluación empieza con las nueve áreas y el Barthel del basal vigente, y se cambia solo lo que haya variado. Lo copiado conserva quién lo anotó, cuándo, su
    /// fuente y su fecha, para que la fecha del borrador no dé a entender que se ha vuelto a comprobar; al guardar un área o el Barthel pasan a ser de quien los guarda. Devuelve el número de la
    /// versión copiada, o null si no hay basal vigente. Va fila a fila, como la firma: con varias filas a la vez, SQL Server puede comprobar las claves recorriendo borradores de otros residentes.</summary>
    private static async Task<int?> CopyCurrentVersionAsync(
        IDbConnection connection, IDbTransaction transaction, BaselineDraftId draftId, ResidentId residentId, CenterId centerId, CancellationToken ct)
    {
        var current = await connection.QuerySingleOrDefaultAsync<CurrentRow>(new CommandDefinition("""
            SELECT cb.version_basal_id AS BaselineVersionId, bv.numero_version AS VersionNumber
              FROM dbo.basales_vigentes_residente cb
              JOIN dbo.basales_version bv ON bv.id = cb.version_basal_id
             WHERE cb.centro_id = @CenterId AND cb.residente_id = @ResidentId
            """, new { CenterId = centerId.Value, ResidentId = residentId.Value }, transaction, cancellationToken: ct));
        if (current is null)
        {
            return null;
        }

        var areas = await connection.QueryAsync<AreaRow>(new CommandDefinition("""
            SELECT a.id AS Id, a.area_codigo AS AreaCode, a.catalogo_version_codigo AS CatalogVersionCode, a.respuestas_json AS AnswerPayload,
                   a.observacion AS Observation,
                   COALESCE(a.fuente_informacion_sustituta_codigo, v.fuente_informacion_comun_codigo) AS InformationSourceOverrideCode,
                   CASE WHEN a.fuente_informacion_sustituta_codigo IS NULL THEN v.fuente_informacion_comun_otro_texto
                        ELSE a.fuente_informacion_sustituta_otro_texto END AS InformationSourceOverrideOtherText,
                   COALESCE(a.fecha_informacion_sustituta, v.fecha_informacion_comun) AS InformationDateOverride,
                   a.registrado_por_cuenta_id AS RecordedByAccountId, a.registrado_por_perfil AS RecordedByProfile, a.registrado_en AS RecordedAt
              FROM dbo.basales_version_areas a
              JOIN dbo.basales_version v ON v.id = a.version_basal_id
             WHERE a.version_basal_id = @VersionId
            """, new { VersionId = current.BaselineVersionId }, transaction, cancellationToken: ct));
        foreach (var area in areas)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.basales_borrador_areas
                    (id, borrador_id, residente_id, centro_id, area_codigo, catalogo_version_codigo, respuestas_json, observacion,
                     fuente_informacion_sustituta_codigo, fuente_informacion_sustituta_otro_texto, fecha_informacion_sustituta,
                     registrado_por_cuenta_id, registrado_por_perfil, registrado_en)
                VALUES (@Id, @DraftId, @ResidentId, @CenterId, @AreaCode, @CatalogVersionCode, @AnswerPayload, @Observation,
                     @InformationSourceOverrideCode, @InformationSourceOverrideOtherText, @InformationDateOverride,
                     @RecordedByAccountId, @RecordedByProfile, @RecordedAt)
                """, new
            {
                Id = Guid.NewGuid(), DraftId = draftId.Value, ResidentId = residentId.Value, CenterId = centerId.Value,
                area.AreaCode, area.CatalogVersionCode, area.AnswerPayload, area.Observation,
                area.InformationSourceOverrideCode, area.InformationSourceOverrideOtherText, area.InformationDateOverride,
                area.RecordedByAccountId, area.RecordedByProfile, area.RecordedAt,
            }, transaction, cancellationToken: ct));
        }

        var barthel = await connection.QuerySingleAsync<BarthelRow>(new CommandDefinition("""
            SELECT id AS Id, fecha_valoracion AS AssessmentDate, puntuacion_total AS TotalScore,
                   registrado_por_cuenta_id AS RecordedByAccountId, registrado_por_perfil AS RecordedByProfile, registrado_en AS RecordedAt
              FROM dbo.basales_version_barthel WHERE version_basal_id = @VersionId
            """, new { VersionId = current.BaselineVersionId }, transaction, cancellationToken: ct));
        var items = await connection.QueryAsync<BarthelItemRow>(new CommandDefinition("""
            SELECT item_codigo AS ItemCode, opcion_seleccionada_codigo AS SelectedOptionCode, puntuacion_otorgada AS AwardedScore
              FROM dbo.basales_version_barthel_items WHERE version_basal_id = @VersionId
            """, new { VersionId = current.BaselineVersionId }, transaction, cancellationToken: ct));
        var barthelId = Guid.NewGuid();
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO dbo.basales_borrador_barthel
                (id, borrador_id, residente_id, centro_id, instrumento_version_codigo, fecha_valoracion, puntuacion_total,
                 registrado_por_cuenta_id, registrado_por_perfil, registrado_en)
            VALUES (@Id, @DraftId, @ResidentId, @CenterId, @Instrument, @AssessmentDate, @TotalScore,
                 @RecordedByAccountId, @RecordedByProfile, @RecordedAt)
            """, new
        {
            Id = barthelId, DraftId = draftId.Value, ResidentId = residentId.Value, CenterId = centerId.Value, Instrument = BarthelInstrument,
            barthel.AssessmentDate, barthel.TotalScore, barthel.RecordedByAccountId, barthel.RecordedByProfile, barthel.RecordedAt,
        }, transaction, cancellationToken: ct));
        foreach (var item in items)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.basales_borrador_barthel_items
                    (id, barthel_id, borrador_id, residente_id, centro_id, instrumento_version_codigo,
                     item_codigo, opcion_seleccionada_codigo, puntuacion_otorgada)
                VALUES (@Id, @BarthelId, @DraftId, @ResidentId, @CenterId, @Instrument, @ItemCode, @SelectedOptionCode, @AwardedScore)
                """, new
            {
                Id = Guid.NewGuid(), BarthelId = barthelId, DraftId = draftId.Value, ResidentId = residentId.Value, CenterId = centerId.Value,
                Instrument = BarthelInstrument, item.ItemCode, item.SelectedOptionCode, item.AwardedScore,
            }, transaction, cancellationToken: ct));
        }
        return current.VersionNumber;
    }

    /// <summary>ENF-20/ENF-21/ENF-22: el estado completo del borrador activo, o null si no hay ninguno que se pueda abrir. Es el propio o, con el permiso que haría falta
    /// para crearlo, el de otra persona para aportar (IsOwn falso). A diferencia de LoadAuthorizedDraftAsync (que exige completitud porque lo usa la firma), aquí se
    /// devuelve lo que exista, aunque esté a medias.</summary>
    public async Task<BaselineDraftDetail?> LoadOwnedDraftAsync(OwnedActiveDraftInput input, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        var draft = await LoadOwnedDraftRowAsync(connection, null, input, ownOnly: false, ct);
        if (draft is null)
        {
            return null;
        }

        var areas = await LoadAreasAsync(connection, null!, draft.Id, ct);
        var barthel = await TryLoadBarthelAsync(connection, null, draft.Id, ct);
        var barthelItems = barthel is null ? [] : await LoadBarthelItemsAsync(connection, null!, barthel.Id, ct);
        // El Barthel no tiene fuente propia: lo copiado se anotó antes de que existiera este borrador.
        var barthelCopied = barthel?.RecordedAt < draft.CreatedAt;

        // Lo que guardó otra persona (u otro perfil de la misma cuenta) lo ve, con su nombre, solo quien creó el borrador; quien aporta no ve ningún nombre.
        var isOwn = IsOwn(draft, input);
        bool Contributed(Guid account, string profile, bool copied) =>
            isOwn && !copied && (account != draft.CreatedByAccountId || profile != draft.CreatedByProfile);
        var contributors = areas.Where(a => Contributed(a.RecordedByAccountId, a.RecordedByProfile, a.InformationSourceOverrideCode is not null)).Select(a => a.RecordedByAccountId)
            .Concat(barthel is not null && Contributed(barthel.RecordedByAccountId, barthel.RecordedByProfile, barthelCopied == true) ? [barthel.RecordedByAccountId] : [])
            .Distinct().ToList();
        var names = contributors.Count == 0 ? new Dictionary<Guid, string>() : (await connection.QueryAsync<(Guid Id, string Name)>(new CommandDefinition("""
            SELECT id, COALESCE(nombre_visible, sujeto_externo) FROM dbo.cuentas WHERE id IN @Ids
            """, new { Ids = contributors }, cancellationToken: ct))).ToDictionary(n => n.Id, n => n.Name);
        BaselineContribution? Contribution(Guid account, string profile, DateTime at, bool copied) => Contributed(account, profile, copied)
            ? new BaselineContribution(names[account], EnumCode.ParseCode<SystemProfile>(profile), new DateTimeOffset(at, TimeSpan.Zero))
            : null;

        return new BaselineDraftDetail(
            BaselineDraftId.From(draft.Id), input.ResidentId, draft.DraftRevision, EnumCode.ParseCode<BaselineReason>(draft.ReasonCode!),
            EnumCode.ParseCode<InformationSourceCode>(draft.CommonInformationSourceCode!), draft.CommonInformationSourceOtherText,
            DateOnly.FromDateTime(draft.CommonInformationDate!.Value), new DateTimeOffset(draft.CreatedAt, TimeSpan.Zero),
            areas.Select(a => new BaselineDraftAreaDetail(
                EnumCode.ParseCode<BaselineArea>(a.AreaCode), BaselineAreaAnswerReader.Parse(EnumCode.ParseCode<BaselineArea>(a.AreaCode), a.AnswerPayload), a.Observation,
                new DateTimeOffset(a.RecordedAt, TimeSpan.Zero), Authorship(a.RecordedByProfile, a.RecordedAt),
                CopiedInformation(a.InformationSourceOverrideCode, a.InformationSourceOverrideOtherText, a.InformationDateOverride),
                Contribution(a.RecordedByAccountId, a.RecordedByProfile, a.RecordedAt, a.InformationSourceOverrideCode is not null))).ToList(),
            new BaselineDraftBarthelDetail(
                barthel?.AssessmentDate is { } assessmentDate ? DateOnly.FromDateTime(assessmentDate) : null, barthel?.TotalScore,
                barthelItems.Select(i => new BarthelItem(EnumCode.ParseCode<BarthelItemCode>(i.ItemCode), i.SelectedOptionCode, i.AwardedScore)).ToList(),
                barthel is null ? null : new DateTimeOffset(barthel.RecordedAt, TimeSpan.Zero),
                IsCopied: barthelCopied,
                RecordedBy: barthel is null ? null : Authorship(barthel.RecordedByProfile, barthel.RecordedAt),
                ContributedBy: barthel is null ? null : Contribution(barthel.RecordedByAccountId, barthel.RecordedByProfile, barthel.RecordedAt, barthelCopied == true)),
            isOwn, EnumCode.ParseCode<SystemProfile>(draft.CreatedByProfile), draft.CreatorCanSign);
    }

    private static bool IsOwn(OwnedDraftRow draft, OwnedActiveDraftInput input) =>
        draft.CreatedByAccountId == input.AccountId.Value && draft.CreatedByProfile == input.ActiveProfile.ToCode();

    public async Task<SystemProfile?> FindActiveDraftProfileAsync(CenterId centerId, ResidentId residentId, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        var profile = await connection.QuerySingleOrDefaultAsync<string?>(new CommandDefinition("""
            SELECT creado_por_perfil FROM dbo.basales_borrador WHERE residente_id = @ResidentId AND centro_id = @CenterId AND estado = 'ACTIVE'
            """, new { ResidentId = residentId.Value, CenterId = centerId.Value }, cancellationToken: ct));
        return profile is null ? null : EnumCode.ParseCode<SystemProfile>(profile);
    }

    /// <summary>ENF-20: guarda (crea o reemplaza) la respuesta de una de las nueve áreas. Upsert por
    /// borrado+inserción, seguro porque la clave única es (borrador_id, area_codigo) y nada referencia a
    /// estas filas como padre.</summary>
    public async Task SaveAreaAsync(SaveBaselineDraftAreaInput input, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        try
        {
            await ResidentRegistrationLock.AcquireStillAdmittedAsync(
                connection, transaction, input.Owner.ResidentId.Value, input.Owner.CenterId.Value, ct);

            var draft = await LoadOwnedDraftRowAsync(connection, transaction, input.Owner, ownOnly: false, ct)
                ?? throw new DomainValidationException("BASELINE_DRAFT_NOT_AUTHORIZED");
            if (input.CheckSeen)
            {
                // La ficha del residente ya está bloqueada: nadie más guarda en este borrador hasta el final de la transacción.
                EnsureUnchanged(await connection.QuerySingleOrDefaultAsync<DateTime?>(new CommandDefinition("""
                    SELECT registrado_en FROM dbo.basales_borrador_areas WHERE borrador_id = @DraftId AND area_codigo = @AreaCode
                    """, new { DraftId = draft.Id, AreaCode = input.AreaCode.ToCode() }, transaction, cancellationToken: ct)), input.SeenRecordedAt);
            }

            await connection.ExecuteAsync(new CommandDefinition("""
                DELETE FROM dbo.basales_borrador_areas WHERE borrador_id = @DraftId AND area_codigo = @AreaCode
                """, new { DraftId = draft.Id, AreaCode = input.AreaCode.ToCode() }, transaction, cancellationToken: ct));

            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.basales_borrador_areas
                    (id, borrador_id, residente_id, centro_id, area_codigo, catalogo_version_codigo, respuestas_json,
                     observacion, registrado_por_cuenta_id, registrado_por_perfil, registrado_en)
                VALUES (@Id, @DraftId, @ResidentId, @CenterId, @AreaCode, 'BASAL_AREAS_V0_1', @AnswerPayload,
                     @Observation, @AccountId, @ActiveProfile, @OccurredAt)
                """, new
            {
                Id = Guid.NewGuid(), DraftId = draft.Id, ResidentId = input.Owner.ResidentId.Value, CenterId = input.Owner.CenterId.Value,
                AreaCode = input.AreaCode.ToCode(), AnswerPayload = JsonSerializer.Serialize(input.Answer, input.Answer.GetType(), ResidAppJson.Options),
                input.Observation, AccountId = input.Owner.AccountId.Value, ActiveProfile = input.Owner.ActiveProfile.ToCode(),
                OccurredAt = DateTimeOffset.UtcNow,
            }, transaction, cancellationToken: ct));

            await AuditContributionAsync(connection, transaction, draft, input.Owner, input.AreaCode.ToCode(), ct);
            await AdvanceDraftRevisionAsync(connection, transaction, draft.Id, input.Owner, ct);
            transaction.Commit();
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
    }

    /// <summary>ENF-21: guarda (crea o reemplaza) los diez ítems de Barthel y su total, derivado siempre en
    /// servidor a partir del catálogo (BarthelCatalog), nunca aceptado como dato de entrada.</summary>
    public async Task SaveBarthelAsync(SaveBaselineDraftBarthelInput input, CancellationToken ct = default)
    {
        // La construcción valida completitud/consistencia (BASELINE_BARTHEL_INCOMPLETE si falla) antes de tocar la base de datos.
        var totalScore = input.Items.Sum(i => i.AwardedScore);
        _ = new BarthelAssessment(input.AssessmentDate.ToString("yyyy-MM-dd"), totalScore, input.Items);

        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        try
        {
            await ResidentRegistrationLock.AcquireStillAdmittedAsync(
                connection, transaction, input.Owner.ResidentId.Value, input.Owner.CenterId.Value, ct);

            var draft = await LoadOwnedDraftRowAsync(connection, transaction, input.Owner, ownOnly: false, ct)
                ?? throw new DomainValidationException("BASELINE_DRAFT_NOT_AUTHORIZED");
            var occurredAt = DateTimeOffset.UtcNow;

            // Si ya había un Barthel se corrige en su sitio. Antes se borraba y se volvía a crear, y el borrado en cascada de sus ítems bloqueaba también los de otros residentes (error 1205).
            var header = new
            {
                Id = Guid.NewGuid(), DraftId = draft.Id, ResidentId = input.Owner.ResidentId.Value, CenterId = input.Owner.CenterId.Value,
                Instrument = BarthelInstrument, AssessmentDate = input.AssessmentDate, TotalScore = totalScore,
                AccountId = input.Owner.AccountId.Value, ActiveProfile = input.Owner.ActiveProfile.ToCode(), OccurredAt = occurredAt,
            };
            var existing = await connection.QuerySingleOrDefaultAsync<ExistingBarthelRow>(new CommandDefinition("""
                SELECT id AS Id, registrado_en AS RecordedAt FROM dbo.basales_borrador_barthel WITH (UPDLOCK, FORCESEEK) WHERE borrador_id = @DraftId
                """, header, transaction, cancellationToken: ct));
            if (input.CheckSeen)
            {
                EnsureUnchanged(existing?.RecordedAt, input.SeenRecordedAt);
            }
            var existingId = existing?.Id;
            await connection.ExecuteAsync(new CommandDefinition(existingId is null
                ? """
                  INSERT INTO dbo.basales_borrador_barthel
                      (id, borrador_id, residente_id, centro_id, instrumento_version_codigo, fecha_valoracion, puntuacion_total,
                       registrado_por_cuenta_id, registrado_por_perfil, registrado_en)
                  VALUES (@Id, @DraftId, @ResidentId, @CenterId, @Instrument, @AssessmentDate, @TotalScore,
                       @AccountId, @ActiveProfile, @OccurredAt)
                  """
                : """
                  UPDATE barthel
                     SET fecha_valoracion = @AssessmentDate, puntuacion_total = @TotalScore,
                         registrado_por_cuenta_id = @AccountId, registrado_por_perfil = @ActiveProfile, registrado_en = @OccurredAt
                    FROM dbo.basales_borrador_barthel barthel WITH (FORCESEEK)
                   WHERE borrador_id = @DraftId
                  """, header, transaction, cancellationToken: ct));

            foreach (var item in input.Items)
            {
                var written = await connection.ExecuteAsync(new CommandDefinition(existingId is null
                    ? """
                      INSERT INTO dbo.basales_borrador_barthel_items
                          (id, barthel_id, borrador_id, residente_id, centro_id, instrumento_version_codigo,
                           item_codigo, opcion_seleccionada_codigo, puntuacion_otorgada)
                      VALUES (@Id, @BarthelId, @DraftId, @ResidentId, @CenterId, @Instrument, @ItemCode, @SelectedOptionCode, @AwardedScore)
                      """
                    : """
                      UPDATE item
                         SET opcion_seleccionada_codigo = @SelectedOptionCode, puntuacion_otorgada = @AwardedScore
                        FROM dbo.basales_borrador_barthel_items item WITH (FORCESEEK (UX_bdbi_item (barthel_id, item_codigo)))
                       WHERE barthel_id = @BarthelId AND item_codigo = @ItemCode
                      """, new
                {
                    Id = Guid.NewGuid(), BarthelId = existingId ?? header.Id, header.DraftId, header.ResidentId,
                    header.CenterId, header.Instrument,
                    ItemCode = item.ItemCode.ToCode(), item.SelectedOptionCode, item.AwardedScore,
                }, transaction, cancellationToken: ct));
                if (written != 1)
                {
                    // Sin esto, una respuesta que no estuviera en la base se quedaría sin corregir y el total no cuadraría con las respuestas que se firman.
                    throw new InvalidOperationException("BASELINE_DRAFT_BARTHEL_ITEM_NOT_WRITTEN");
                }
            }

            await AuditContributionAsync(connection, transaction, draft, input.Owner, "BARTHEL", ct);
            await AdvanceDraftRevisionAsync(connection, transaction, draft.Id, input.Owner, ct);
            transaction.Commit();
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
    }

    /// <summary>Lo guardado ahora tiene que ser lo que había al abrir el formulario: si no, alguien lo ha vuelto a guardar mientras tanto (otra persona al aportar, o
    /// la misma en otra pestaña) y no se pisa sin que lo vea.</summary>
    private static void EnsureUnchanged(DateTime? current, DateTimeOffset? seen)
    {
        if (current?.Ticks != seen?.UtcTicks)
        {
            throw new DomainValidationException("BASELINE_DRAFT_PART_CHANGED");
        }
    }

    /// <summary>Quien no creó el borrador (otra cuenta, u otro perfil de la misma) aporta: queda en la auditoría quién, cuándo, en qué borrador y qué parte (el código del
    /// área o BARTHEL, en la justificación), sin el contenido (Orlando, 2026-12-18). No sale en la trazabilidad de Dirección Clínica, que enseña el nombre de quien actúa.</summary>
    private static async Task AuditContributionAsync(
        IDbConnection connection, IDbTransaction transaction, OwnedDraftRow draft, OwnedActiveDraftInput writer, string part, CancellationToken ct)
    {
        if (IsOwn(draft, writer))
        {
            return;
        }
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO dbo.eventos_auditoria (id, cuenta_id, perfil_activo, centro_id, unidad_id, residente_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en, justificacion)
            VALUES (@Id, @AccountId, @ActiveProfile, @CenterId, @UnitId, @ResidentId, 'BASELINE_DRAFT', @DraftId, 'BASELINE_DRAFT_CONTRIBUTE', @OccurredAt, @Part)
            """, new
        {
            Id = Guid.NewGuid(), AccountId = writer.AccountId.Value, ActiveProfile = writer.ActiveProfile.ToCode(), CenterId = writer.CenterId.Value,
            draft.UnitId, ResidentId = writer.ResidentId.Value, DraftId = draft.Id, OccurredAt = DateTimeOffset.UtcNow, Part = part,
        }, transaction, cancellationToken: ct));
    }

    /// <summary>Cada guardado sube la revisión del borrador, para que la firma rechace una confirmación abierta antes. Va lo último de la transacción: los disparadores de las áreas y del Barthel leen el
    /// borrador, y con su fila ya bloqueada dos guardados de residentes distintos podrían esperarse entre sí.</summary>
    private static async Task AdvanceDraftRevisionAsync(
        IDbConnection connection, IDbTransaction transaction, Guid draftId, OwnedActiveDraftInput owner, CancellationToken ct)
    {
        var updated = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE draft
               SET revision_borrador = revision_borrador + 1, actualizado_por_cuenta_id = @AccountId, actualizado_por_perfil = @ActiveProfile, actualizado_en = @OccurredAt
              FROM dbo.basales_borrador draft WITH (FORCESEEK)
             WHERE id = @DraftId AND estado = 'ACTIVE'
            """, new
        {
            DraftId = draftId, AccountId = owner.AccountId.Value, ActiveProfile = owner.ActiveProfile.ToCode(), OccurredAt = DateTimeOffset.UtcNow,
        }, transaction, cancellationToken: ct));
        if (updated != 1)
        {
            throw new DomainValidationException("BASELINE_DRAFT_NOT_AUTHORIZED");
        }
    }

    /// <summary>ENF-20 "cancelar el borrador propio con motivo" y, desde el 0138 (D1-P05; Orlando, 2026-12-18), el de otra persona cuando desde la cuenta y el
    /// perfil que lo crearon ya no se puede firmar: con el permiso que haría falta para crearlo en su unidad (el mismo que para aportar), un motivo corto y una fila
    /// de auditoría sin el motivo, que sale en la trazabilidad de Dirección Clínica. Mantiene revision_borrador sin cambios (TR_bd_transition_guard lo exige así
    /// fuera de una transición ACTIVE-a-ACTIVE).</summary>
    public async Task CancelDraftAsync(CancelBaselineDraftInput input, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        try
        {
            await ResidentRegistrationLock.AcquireStillAdmittedAsync(
                connection, transaction, input.Owner.ResidentId.Value, input.Owner.CenterId.Value, ct);

            var draft = await LoadOwnedDraftRowAsync(connection, transaction, input.Owner, ownOnly: false, ct)
                ?? throw new DomainValidationException("BASELINE_DRAFT_NOT_AUTHORIZED");
            // Quien aporta, mientras quien lo creó aún puede firmarlo, no cancela: lo mismo que sin permiso.
            var creatorAbsent = !IsOwn(draft, input.Owner);
            if (creatorAbsent && draft.CreatorCanSign)
            {
                throw new DomainValidationException("BASELINE_DRAFT_NOT_AUTHORIZED");
            }
            // El navegador cuenta cada salto de línea como un carácter (maxlength) y lo envía como dos: aquí también cuenta uno, y así se guarda.
            var reason = creatorAbsent ? input.Reason.ReplaceLineEndings("\n") : input.Reason;
            if (creatorAbsent && reason.Length > CancelBaselineDraftInput.AbsentCreatorReasonMaxLength)
            {
                throw new DomainValidationException("BASELINE_DRAFT_CANCELLATION_REASON_TOO_LONG");
            }
            var occurredAt = DateTimeOffset.UtcNow;

            var updatedRows = await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.basales_borrador
                   SET estado = 'CANCELLED', cancelado_en = @OccurredAt, cancelado_por_cuenta_id = @AccountId,
                       cancelado_por_perfil = @ActiveProfile, motivo_cancelacion = @Reason, cancelado_por_creador_ausente = @CreatorAbsent
                 WHERE id = @DraftId AND estado = 'ACTIVE'
                """, new
            {
                DraftId = draft.Id, OccurredAt = occurredAt, AccountId = input.Owner.AccountId.Value,
                ActiveProfile = input.Owner.ActiveProfile.ToCode(), Reason = reason, CreatorAbsent = creatorAbsent,
            }, transaction, cancellationToken: ct));
            if (updatedRows != 1)
            {
                throw new DomainValidationException("BASELINE_DRAFT_NOT_AUTHORIZED");
            }
            if (creatorAbsent)
            {
                await connection.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO dbo.eventos_auditoria (id, cuenta_id, perfil_activo, centro_id, unidad_id, residente_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
                    VALUES (@Id, @AccountId, @ActiveProfile, @CenterId, @UnitId, @ResidentId, 'BASELINE_DRAFT', @DraftId, 'BASELINE_DRAFT_CANCEL_ABSENT', @OccurredAt)
                    """, new
                {
                    Id = Guid.NewGuid(), AccountId = input.Owner.AccountId.Value, ActiveProfile = input.Owner.ActiveProfile.ToCode(),
                    CenterId = input.Owner.CenterId.Value, draft.UnitId, ResidentId = input.Owner.ResidentId.Value, DraftId = draft.Id, OccurredAt = occurredAt,
                }, transaction, cancellationToken: ct));
            }

            transaction.Commit();
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
    }

    /// <summary>El mismo permiso vigente que LoadAuthorizedDraftAsync exige para firmar, pero sin requerir completitud ni una revisión esperada concreta. Con ownOnly,
    /// "el borrador activo que esta cuenta, con este perfil, creó para este residente" (cancelar); sin él, también el de otra persona, para aportar (CJ, 2026-12-17,
    /// 1.2): con el permiso que haría falta para crear ese borrador, en su unidad (Orlando, 2026-12-18). CreatorCanSign: si desde la cuenta y el perfil que lo crearon
    /// aún se podría firmar (cuenta activa, con ese perfil, la unidad y el permiso vigentes); si no, quien puede aportar puede cancelarlo (D1-P05; 0138).</summary>
    private static async Task<OwnedDraftRow?> LoadOwnedDraftRowAsync(
        IDbConnection connection, IDbTransaction? transaction, OwnedActiveDraftInput input, bool ownOnly, CancellationToken ct) =>
        await connection.QuerySingleOrDefaultAsync<OwnedDraftRow>(new CommandDefinition($"""
            SELECT d.id AS Id, d.revision_borrador AS DraftRevision, d.motivo_codigo AS ReasonCode,
                   d.fuente_informacion_comun_codigo AS CommonInformationSourceCode,
                   d.fuente_informacion_comun_otro_texto AS CommonInformationSourceOtherText,
                   d.fecha_informacion_comun AS CommonInformationDate, d.creado_en AS CreatedAt,
                   d.creado_por_cuenta_id AS CreatedByAccountId, d.creado_por_perfil AS CreatedByProfile, d.creado_en_unidad_id AS UnitId,
                   CAST(CASE WHEN EXISTS (
                     SELECT 1 FROM dbo.cuentas creator
                     JOIN dbo.ambitos_perfil cps ON cps.cuenta_id = creator.id AND cps.centro_id = d.centro_id
                          AND cps.perfil_codigo = d.creado_por_perfil AND cps.estado = 'ACTIVE'
                     JOIN dbo.ambitos_perfil_unidad cpus ON cpus.ambito_perfil_id = cps.id AND cpus.centro_id = cps.centro_id
                          AND cpus.unidad_id = d.creado_en_unidad_id AND cpus.revocado_en IS NULL
                     JOIN dbo.permisos_perfil cpp ON cpp.ambito_perfil_id = cps.id AND cpp.centro_id = cps.centro_id AND cpp.revocado_en IS NULL
                          AND cpp.permiso_codigo = CASE WHEN d.motivo_codigo = 'ALTA' THEN 'BASELINE_INITIAL_COMPLETE' ELSE 'BASELINE_REEVALUATE' END
                    WHERE creator.id = d.creado_por_cuenta_id AND creator.estado = 'ACTIVE') THEN 1 ELSE 0 END AS BIT) AS CreatorCanSign
              FROM dbo.basales_borrador d
             WHERE d.residente_id = @ResidentId AND d.centro_id = @CenterId AND d.estado = 'ACTIVE'
               {(ownOnly ? "AND d.creado_por_cuenta_id = @AccountId AND d.creado_por_perfil = @ActiveProfile" : "")}
               AND EXISTS (
                 SELECT 1 FROM dbo.ambitos_perfil ps
                 JOIN dbo.ambitos_perfil_unidad pus ON pus.ambito_perfil_id = ps.id AND pus.centro_id = ps.centro_id
                      AND pus.unidad_id = d.creado_en_unidad_id AND pus.revocado_en IS NULL
                 JOIN dbo.permisos_perfil pp ON pp.ambito_perfil_id = ps.id AND pp.centro_id = ps.centro_id AND pp.revocado_en IS NULL
                WHERE ps.cuenta_id = @AccountId AND ps.centro_id = @CenterId AND ps.perfil_codigo = @ActiveProfile AND ps.estado = 'ACTIVE'
                  AND pp.permiso_codigo = CASE WHEN d.motivo_codigo = 'ALTA' THEN 'BASELINE_INITIAL_COMPLETE' ELSE 'BASELINE_REEVALUATE' END)
            """, new
        {
            AccountId = input.AccountId.Value, ActiveProfile = input.ActiveProfile.ToCode(),
            CenterId = input.CenterId.Value, ResidentId = input.ResidentId.Value,
        }, transaction, cancellationToken: ct));

    private static async Task<BarthelRow?> TryLoadBarthelAsync(IDbConnection c, IDbTransaction? t, Guid draftId, CancellationToken ct) =>
        await c.QuerySingleOrDefaultAsync<BarthelRow>(new CommandDefinition("""
            SELECT id AS Id, fecha_valoracion AS AssessmentDate, puntuacion_total AS TotalScore,
                   registrado_por_cuenta_id AS RecordedByAccountId, registrado_por_perfil AS RecordedByProfile, registrado_en AS RecordedAt
              FROM dbo.basales_borrador_barthel WHERE borrador_id = @DraftId
            """, new { DraftId = draftId }, t, cancellationToken: ct));

    private static async Task<CreateBaselineDraftResult?> FindCreateDraftIdempotencyAsync(
        IDbConnection connection, IDbTransaction? transaction, Guid accountId, Guid operationId, string requestHash, CancellationToken ct)
    {
        var row = await connection.QuerySingleOrDefaultAsync<IdempotencyRow>(new CommandDefinition("""
            SELECT hash_solicitud AS RequestHash, estado AS Status, resultado_json AS ResultJson
              FROM dbo.operaciones_idempotencia WHERE cuenta_id = @AccountId AND accion_codigo = 'BASELINE_DRAFT_CREATE' AND operacion_id = @OperationId
            """, new { AccountId = accountId, OperationId = operationId }, transaction, cancellationToken: ct));
        if (row is null)
        {
            return null;
        }
        if (row.RequestHash != requestHash)
        {
            throw new DomainValidationException("IDEMPOTENCY_KEY_REUSED");
        }
        return row.Status == "SUCCEEDED" && row.ResultJson is not null
            ? JsonSerializer.Deserialize<CreateBaselineDraftResult>(row.ResultJson, ResidAppJson.Options)
            : null;
    }

    // CommonInformationDate/AssessmentDate/InformationDateOverride se leen como DateTime, no DateOnly: el
    // deserializador de Dapper basado en constructor (records) no aplica DapperDateOnlyTypeHandler para
    // materializar parámetros — solo lo aplica al enlazar parámetros de escritura. Descubierto al ejecutar
    // por primera vez el ciclo completo crear-borrador -> firmar contra SQL Server real (antes de este
    // grupo, SignDraftAsync nunca se había ejercido con un borrador real). La conversión a DateOnly ocurre
    // en el código que consume la fila, no en la fila misma.
    private sealed record OwnedDraftRow(
        Guid Id, int DraftRevision, string? ReasonCode, string? CommonInformationSourceCode,
        string? CommonInformationSourceOtherText, DateTime? CommonInformationDate, DateTime CreatedAt,
        Guid CreatedByAccountId, string CreatedByProfile, Guid UnitId, bool CreatorCanSign);

    private sealed record CancelledNoticeRow(DateTime CancelledAt, bool CreatorAbsent);

    private sealed record ExistingBarthelRow(Guid Id, DateTime RecordedAt);

    private static async Task<DraftRow?> LoadAuthorizedDraftAsync(
        IDbConnection connection, IDbTransaction transaction, SignBaselineDraftInput input, CancellationToken ct) =>
        await connection.QuerySingleOrDefaultAsync<DraftRow>(new CommandDefinition("""
            SELECT d.id AS Id, d.residente_id AS ResidentId, d.centro_id AS CenterId, d.creado_en_unidad_id AS CreatedInUnitId,
                   d.motivo_codigo AS ReasonCode, d.fuente_informacion_comun_codigo AS CommonInformationSourceCode,
                   d.fuente_informacion_comun_otro_texto AS CommonInformationSourceOtherText,
                   d.fecha_informacion_comun AS CommonInformationDate, d.creado_por_cuenta_id AS CreatedByAccountId,
                   d.creado_por_perfil AS CreatedByProfile, d.creado_en AS CreatedAt, d.revision_borrador AS DraftRevision
              FROM dbo.basales_borrador d
              JOIN dbo.residentes r ON r.id = d.residente_id AND r.centro_id = d.centro_id
              JOIN dbo.intervalos_ubicacion_residente li ON li.residente_id = d.residente_id AND li.centro_id = d.centro_id AND li.vigente_hasta IS NULL
              JOIN dbo.cuentas a ON a.id = @AccountId AND a.estado = 'ACTIVE'
             WHERE d.id = @DraftId AND d.centro_id = @CenterId AND d.residente_id = @ResidentId
               AND d.creado_en_unidad_id = @UnitId AND li.unidad_id = @UnitId
               AND d.estado = 'ACTIVE'
               AND d.creado_por_cuenta_id = @AccountId AND d.creado_por_perfil = @ActiveProfile
               AND r.estado = 'ACTIVE'
               AND d.motivo_codigo IS NOT NULL AND d.fuente_informacion_comun_codigo IS NOT NULL AND d.fecha_informacion_comun IS NOT NULL
               AND EXISTS (
                 SELECT 1 FROM dbo.ambitos_perfil ps
                 JOIN dbo.ambitos_perfil_unidad pus ON pus.ambito_perfil_id = ps.id AND pus.centro_id = ps.centro_id
                      AND pus.unidad_id = @UnitId AND pus.revocado_en IS NULL
                 JOIN dbo.permisos_perfil pp ON pp.ambito_perfil_id = ps.id AND pp.centro_id = ps.centro_id AND pp.revocado_en IS NULL
                WHERE ps.cuenta_id = @AccountId AND ps.centro_id = @CenterId AND ps.perfil_codigo = @ActiveProfile AND ps.estado = 'ACTIVE'
                  AND pp.permiso_codigo = CASE WHEN d.motivo_codigo = 'ALTA' THEN 'BASELINE_INITIAL_COMPLETE' ELSE 'BASELINE_REEVALUATE' END)
            """, new
        {
            AccountId = input.AccountId.Value, DraftId = input.DraftId.Value, CenterId = input.CenterId.Value,
            ResidentId = input.ResidentId.Value, UnitId = input.UnitId.Value,
            ActiveProfile = input.ActiveProfile.ToCode(),
        }, transaction, cancellationToken: ct));

    private static async Task<IReadOnlyList<AreaRow>> LoadAreasAsync(IDbConnection c, IDbTransaction t, Guid draftId, CancellationToken ct) =>
        (await c.QueryAsync<AreaRow>(new CommandDefinition("""
            SELECT id AS Id, area_codigo AS AreaCode, catalogo_version_codigo AS CatalogVersionCode, respuestas_json AS AnswerPayload,
                   observacion AS Observation, fuente_informacion_sustituta_codigo AS InformationSourceOverrideCode,
                   fuente_informacion_sustituta_otro_texto AS InformationSourceOverrideOtherText,
                   fecha_informacion_sustituta AS InformationDateOverride, registrado_por_cuenta_id AS RecordedByAccountId,
                   registrado_por_perfil AS RecordedByProfile, registrado_en AS RecordedAt
              FROM dbo.basales_borrador_areas WHERE borrador_id = @DraftId ORDER BY area_codigo
            """, new { DraftId = draftId }, t, cancellationToken: ct))).ToList();

    private static async Task<BarthelRow> LoadBarthelAsync(IDbConnection c, IDbTransaction t, Guid draftId, CancellationToken ct)
    {
        var row = await c.QuerySingleOrDefaultAsync<BarthelRow>(new CommandDefinition("""
            SELECT id AS Id, fecha_valoracion AS AssessmentDate, puntuacion_total AS TotalScore,
                   registrado_por_cuenta_id AS RecordedByAccountId, registrado_por_perfil AS RecordedByProfile, registrado_en AS RecordedAt
              FROM dbo.basales_borrador_barthel WHERE borrador_id = @DraftId
            """, new { DraftId = draftId }, t, cancellationToken: ct));
        return row is null || row.AssessmentDate is null || row.TotalScore is null
            ? throw new DomainValidationException("BASELINE_BARTHEL_INCOMPLETE")
            : row;
    }

    private static async Task<IReadOnlyList<BarthelItemRow>> LoadBarthelItemsAsync(IDbConnection c, IDbTransaction t, Guid barthelId, CancellationToken ct) =>
        (await c.QueryAsync<BarthelItemRow>(new CommandDefinition("""
            SELECT item_codigo AS ItemCode, opcion_seleccionada_codigo AS SelectedOptionCode, puntuacion_otorgada AS AwardedScore
              FROM dbo.basales_borrador_barthel_items WHERE barthel_id = @BarthelId ORDER BY item_codigo
            """, new { BarthelId = barthelId }, t, cancellationToken: ct))).ToList();

    /// <summary>Traduce assertAllBaselineAreasComplete de validation.ts: 9 áreas, sin duplicados, cada
    /// payload válido para su record de dominio (la construcción del record ya aplica las reglas
    /// cruzadas).</summary>
    private static void AssertAllAreasComplete(IReadOnlyList<AreaRow> areas)
    {
        var codes = areas.Select(a => a.AreaCode).ToHashSet();
        if (areas.Count != 9 || codes.Count != 9)
        {
            throw new DomainValidationException("BASELINE_AREAS_INCOMPLETE");
        }
        foreach (var area in areas)
        {
            BaselineAreaAnswerReader.Parse(EnumCode.ParseCode<BaselineArea>(area.AreaCode), area.AnswerPayload);
        }
    }

    private static async Task<SignBaselineDraftResult?> FindSignIdempotencyAsync(
        IDbConnection connection, IDbTransaction? transaction, SignBaselineDraftInput input, string requestHash, CancellationToken ct)
    {
        var row = await connection.QuerySingleOrDefaultAsync<IdempotencyRow>(new CommandDefinition("""
            SELECT hash_solicitud AS RequestHash, estado AS Status, resultado_json AS ResultJson
              FROM dbo.operaciones_idempotencia WHERE cuenta_id = @AccountId AND accion_codigo = 'BASELINE_SIGN' AND operacion_id = @OperationId
            """, new { AccountId = input.AccountId.Value, input.OperationId }, transaction, cancellationToken: ct));
        if (row is null)
        {
            return null;
        }
        if (row.RequestHash != requestHash)
        {
            throw new DomainValidationException("IDEMPOTENCY_KEY_REUSED");
        }
        return row.Status == "SUCCEEDED" && row.ResultJson is not null
            ? JsonSerializer.Deserialize<SignBaselineDraftResult>(row.ResultJson, ResidAppJson.Options)
            : null;
    }

    /// <summary>La declaración que ampara una lectura: la que reutiliza o, si no, la que creó ella misma, cuyo id es el OperationId.</summary>
    private static Guid DeclarationOf(ClinicalDirectionReadInput input) => input.ReuseDeclarationId ?? input.OperationId;

    private sealed record PreviousRead(IReadOnlyList<AuditedBaselineHeader> Headers, Guid? CurrentBaselineId, bool DeclarationActive);

    private sealed record ReadIdempotencyRow(string RequestHash, string Status, string? ResultJson, Guid? CurrentBaselineId, bool DeclarationActive);

    /// <summary>La lectura ya hecha con este OperationId, la versión del basal que está vigente ahora y si su declaración sigue vigente para esta cuenta, ámbito y residente.</summary>
    private static async Task<PreviousRead?> FindReadIdempotencyAsync(
        IDbConnection connection, ClinicalDirectionReadInput input, string requestHash, CancellationToken ct)
    {
        var row = await connection.QuerySingleOrDefaultAsync<ReadIdempotencyRow>(new CommandDefinition("""
            SELECT operation.hash_solicitud AS RequestHash, operation.estado AS Status, operation.resultado_json AS ResultJson,
                   (SELECT cur.version_basal_id FROM dbo.basales_vigentes_residente cur
                     WHERE cur.centro_id = @CenterId AND cur.residente_id = @ResidentId) AS CurrentBaselineId,
                   CAST(CASE WHEN EXISTS (
                       SELECT 1 FROM dbo.declaraciones_acceso_clinico declaration
                        WHERE declaration.id = @DeclarationId AND declaration.cuenta_id = @AccountId
                          AND declaration.ambito_perfil_id = @ProfileScopeId AND declaration.residente_id = @ResidentId
                          AND declaration.terminada_en IS NULL AND declaration.caduca_en > SYSUTCDATETIME()) THEN 1 ELSE 0 END AS BIT) AS DeclarationActive
              FROM dbo.operaciones_idempotencia operation
             WHERE operation.cuenta_id = @AccountId AND operation.accion_codigo = 'CLINICAL_DETAIL_READ' AND operation.operacion_id = @OperationId
            """, new
        {
            DeclarationId = DeclarationOf(input), AccountId = input.AccountId.Value, CenterId = input.CenterId.Value, input.ProfileScopeId,
            ResidentId = input.ResidentId.Value, input.OperationId,
        }, cancellationToken: ct));
        if (row is null)
        {
            return null;
        }
        if (row.RequestHash != requestHash)
        {
            throw new DomainValidationException("IDEMPOTENCY_KEY_REUSED");
        }
        return row is { Status: "SUCCEEDED", ResultJson: { } json }
            ? new(JsonSerializer.Deserialize<IReadOnlyList<AuditedBaselineHeader>>(json, ResidAppJson.Options)!, row.CurrentBaselineId, row.DeclarationActive)
            : null;
    }

    private sealed record CurrentRow(Guid BaselineVersionId, int VersionNumber);

    // DateTimeOffset tampoco lo acepta el deserializador de Dapper basado en constructor (records): igual
    // que DateOnly (ver comentario junto a OwnedDraftRow), solo System.DateTime "tal cual" viene de una
    // columna DATETIME2 en esta ruta. La conversión a DateTimeOffset ocurre donde el valor sale hacia un
    // tipo de dominio/puerto público.
    private sealed record CurrentVersionRow(Guid Id, int VersionNumber, string ReasonCode, DateTime SignedAt);

    private sealed record HistoryRow(
        int VersionNumber, string ReasonCode, string SignedByProfile, DateTime SignedAt, int BarthelTotal, bool IsCurrent,
        int? ReplacesVersionNumber);

    private sealed record VersionRow(
        Guid Id, int VersionNumber, string ReasonCode, string SignedByProfile, DateTime SignedAt, int BarthelTotal, bool IsCurrent,
        int? ReplacesVersionNumber, string InformationSourceCode, string? InformationSourceOtherText, DateTime InformationDate,
        DateTime BarthelDate, string BarthelRecordedByProfile, DateTime BarthelRecordedAt);

    private sealed record CurrentAreaRow(
        string AreaCode, string AnswerPayload, string? Observation,
        string? InformationSourceOverrideCode, string? InformationSourceOverrideOtherText, DateTime? InformationDateOverride,
        string RecordedByProfile, DateTime RecordedAt);

    private sealed record DraftRow(
        Guid Id, Guid ResidentId, Guid CenterId, Guid CreatedInUnitId, string ReasonCode, string CommonInformationSourceCode,
        string? CommonInformationSourceOtherText, DateTime CommonInformationDate, Guid CreatedByAccountId,
        string CreatedByProfile, DateTime CreatedAt, int DraftRevision);

    private sealed record AreaRow(
        Guid Id, string AreaCode, string CatalogVersionCode, string AnswerPayload, string? Observation,
        string? InformationSourceOverrideCode, string? InformationSourceOverrideOtherText, DateTime? InformationDateOverride,
        Guid RecordedByAccountId, string RecordedByProfile, DateTime RecordedAt);

    private sealed record BarthelRow(
        Guid Id, DateTime? AssessmentDate, int? TotalScore, Guid RecordedByAccountId, string RecordedByProfile, DateTime RecordedAt);

    private sealed record BarthelItemRow(string ItemCode, string SelectedOptionCode, int AwardedScore);

    private sealed record IdempotencyRow(string RequestHash, string Status, string? ResultJson);

    private sealed record AuditedHeaderRow(Guid Id, int VersionNumber, string ReasonCode, DateTime SignedAt);
}

file static class SignRequestHash
{
    public static string Of(SignBaselineDraftInput input)
    {
        var canonical = JsonSerializer.Serialize(new object[]
        {
            input.AccountId.Value, input.ActiveProfile.ToCode(), input.CenterId.Value, input.UnitId.Value,
            input.ResidentId.Value, input.DraftId.Value, input.ExpectedDraftRevision, input.OperationId,
        });
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }
}

file static class CreateDraftRequestHash
{
    public static string Of(CreateBaselineDraftInput input)
    {
        var canonical = JsonSerializer.Serialize(new object?[]
        {
            input.AccountId.Value, input.ActiveProfile.ToCode(), input.CenterId.Value, input.UnitId.Value, input.ResidentId.Value,
            input.ReasonCode.ToCode(), input.CommonInformationSourceCode.ToCode(), input.CommonInformationSourceOtherText,
            input.CommonInformationDate.ToString("yyyy-MM-dd"), input.OperationId,
        });
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }
}

internal static class ReadRequestHash
{
    // La declaración que ampara la lectura (DeclarationOf), no ReuseDeclarationId: reintentar la primera con la cookie ya escrita es la misma petición. Con otra declaración,
    // aunque repita finalidad y justificación, es otra.
    public static string Of(ClinicalDirectionReadInput input, Guid declarationId)
    {
        var canonical = JsonSerializer.Serialize(new object[]
        {
            input.AccountId.Value, input.CenterId.Value, input.UnitId.Value, input.ResidentId.Value,
            input.ResourceType.ToCode(), input.Purpose.ToCode(), input.OperationId, input.ProfileScopeId, input.Justification, declarationId,
        });
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }
}

/// <summary>Traduce el switch de assertCompleteBaselineAreaAnswer: deserializa el JSON persistido al
/// record de dominio correcto según el área; la propia construcción del record ya valida (lanza
/// DomainValidationException si algo incumple una regla cruzada).</summary>
internal static class BaselineAreaAnswerReader
{
    public static IBaselineAreaAnswer Parse(BaselineArea area, string json)
    {
        try
        {
            return area switch
            {
                BaselineArea.Movilidad => JsonSerializer.Deserialize<MobilityAreaAnswer>(json, ResidAppJson.Options)!,
                BaselineArea.Alimentacion => JsonSerializer.Deserialize<FeedingAreaAnswer>(json, ResidAppJson.Options)!,
                BaselineArea.Continencia => JsonSerializer.Deserialize<ContinenceAreaAnswer>(json, ResidAppJson.Options)!,
                BaselineArea.AseoHigiene => JsonSerializer.Deserialize<PersonalCareAreaAnswer>(json, ResidAppJson.Options)!,
                BaselineArea.Cognicion => JsonSerializer.Deserialize<CognitionAreaAnswer>(json, ResidAppJson.Options)!,
                BaselineArea.Comunicacion => JsonSerializer.Deserialize<CommunicationAreaAnswer>(json, ResidAppJson.Options)!,
                BaselineArea.Conducta => JsonSerializer.Deserialize<BehaviorAreaAnswer>(json, ResidAppJson.Options)!,
                BaselineArea.Sueno => JsonSerializer.Deserialize<SleepAreaAnswer>(json, ResidAppJson.Options)!,
                BaselineArea.AyudasHabituales => JsonSerializer.Deserialize<UsualAidsAreaAnswer>(json, ResidAppJson.Options)!,
                _ => throw new DomainValidationException("BASELINE_AREA_PAYLOAD_INVALID"),
            };
        }
        catch (JsonException)
        {
            throw new DomainValidationException("BASELINE_AREA_PAYLOAD_INVALID");
        }
    }
}
