using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using ResidApp.Application.Ports;
using ResidApp.Application.Sessions;
using ResidApp.Application.UseCases;
using ResidApp.IA;
using ResidApp.Infrastructure.Authorization;
using ResidApp.Infrastructure.Correo;
using ResidApp.Infrastructure.Identity;
using ResidApp.Infrastructure.Intercambio;
using ResidApp.Infrastructure.Modules;
using ResidApp.Infrastructure.Pdf;
using ResidApp.Infrastructure.Persistence;
using ResidApp.Infrastructure.Registro;
using ResidApp.Web.Controllers;
using ResidApp.Web.Correo;
using ResidApp.Web.Models;
using ResidApp.Web.Pregunta;
using ResidApp.Web.Security;

var builder = WebApplication.CreateBuilder(args);
// No decir qué servidor es (M3): sin la cabecera «Server: Kestrel».
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

// Add services to the container.
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add<InvalidIdentifierFilter>();
    options.Filters.Add<UnreadRedirectNoticeFilter>();
    // Mensajes de enlace del modelo en español (p. ej., un identificador mal escrito); por defecto salen en inglés.
    var messages = options.ModelBindingMessageProvider;
    messages.SetAttemptedValueIsInvalidAccessor((value, field) => $"«{value}» no es un valor válido para {field}.");
    messages.SetNonPropertyAttemptedValueIsInvalidAccessor(value => $"«{value}» no es un valor válido.");
    messages.SetUnknownValueIsInvalidAccessor(field => $"El valor de {field} no es válido.");
    messages.SetNonPropertyUnknownValueIsInvalidAccessor(() => "El valor no es válido.");
    messages.SetValueIsInvalidAccessor(value => $"«{value}» no es un valor válido.");
    messages.SetValueMustBeANumberAccessor(field => $"{field} tiene que ser un número.");
    messages.SetNonPropertyValueMustBeANumberAccessor(() => "Tiene que ser un número.");
    messages.SetValueMustNotBeNullAccessor(_ => "Este campo es obligatorio.");
    messages.SetMissingBindRequiredValueAccessor(field => $"Falta el valor de {field}.");
    messages.SetMissingKeyOrValueAccessor(() => "Falta un valor.");
    messages.SetMissingRequestBodyRequiredValueAccessor(() => "Falta el contenido de la petición.");
    // Y los de las reglas de los formularios (longitud, obligatorio, intervalo) que no traen mensaje propio.
    options.ModelMetadataDetailsProviders.Add(new SpanishValidationMessages());
});
builder.Services.AddHttpContextAccessor();

var connectionString = builder.Configuration.GetConnectionString("ResidApp")
    ?? throw new InvalidOperationException(
        "Falta la cadena de conexión 'ResidApp'. En desarrollo, configúrala con " +
        "\"dotnet user-secrets set ConnectionStrings:ResidApp <cadena>\" desde src/ResidApp.Web; nunca en appsettings.json.");
DapperDateOnlyTypeHandler.Register();
// ADR 0008: cada conexión lleva el sujeto verificado y el ámbito activo para la seguridad por filas de SQL (0030).
builder.Services.AddScoped<ITenantContext, RequestTenantContext>();
builder.Services.AddScoped(services => new SqlConnectionFactory(connectionString, services.GetRequiredService<ITenantContext>()));

builder.Services.AddScoped<IResidentRepository, SqlResidentRepository>();
builder.Services.AddScoped<IBaselineRepository, SqlBaselineRepository>();
builder.Services.AddScoped<IAuthorizationEvidenceProvider, SqlAuthorizationEvidenceProvider>();
builder.Services.AddScoped<IProfileScopeDirectoryProvider, SqlProfileScopeDirectoryProvider>();
builder.Services.AddScoped<IAssignedResidentDirectory, SqlAssignedResidentDirectory>();
builder.Services.AddScoped<IEnfermeriaResidentDirectory, SqlEnfermeriaResidentDirectory>();
builder.Services.AddScoped<IDailyClosureRepository, SqlDailyClosureRepository>();
builder.Services.AddScoped<IClinicalEventRepository, SqlClinicalEventRepository>();
builder.Services.AddScoped<IChangeInboxDirectory, SqlChangeInboxDirectory>();
builder.Services.AddScoped<ISupervisionDirectory, SqlSupervisionDirectory>();
builder.Services.AddScoped<ITransferHistoryAccess, SqlTransferHistoryAccess>();
builder.Services.AddScoped<IAdministracionResidentDirectory, SqlAdministracionResidentDirectory>();
builder.Services.AddScoped<IResidentIdentityRepository, SqlResidentIdentityRepository>();
builder.Services.AddScoped<IResidentPhotoRepository, SqlResidentPhotoRepository>();
builder.Services.AddScoped<IHealthBackgroundRepository, SqlHealthBackgroundRepository>();
builder.Services.AddScoped<IExternalAppointmentRepository, SqlExternalAppointmentRepository>();
builder.Services.AddScoped<IExternalAppointmentFamilySettings, SqlExternalAppointmentRepository>();
builder.Services.AddScoped<IFamilyExternalAppointments, SqlFamilyExternalAppointments>();
builder.Services.AddScoped<IAttendanceStore, SqlAttendanceRepository>();
builder.Services.AddScoped<IStaffScheduleStore, SqlStaffScheduleRepository>();
builder.Services.AddScoped<IDayShiftStore, SqlDayShiftRepository>();
builder.Services.AddScoped<IAttendanceRectificationStore, SqlAttendanceRectificationRepository>();
builder.Services.AddScoped<IReturnHomeStore, SqlReturnHomeRepository>();
builder.Services.AddScoped<IResidentFamilyRepository, SqlResidentFamilyRepository>();
builder.Services.AddScoped<IResidentTransferRepository, SqlResidentTransferRepository>();
builder.Services.AddScoped<IResidentStatusRepository, SqlResidentStatusRepository>();
builder.Services.AddScoped<IResidentStatusDirectory, SqlResidentStatusDirectory>();
builder.Services.AddScoped<IProfessionalAccountDirectory, SqlProfessionalAccountDirectory>();
builder.Services.AddScoped<IProfessionalAccountRepository, SqlProfessionalAccountRepository>();
builder.Services.AddScoped<ICenterStructureDirectory, SqlCenterStructureDirectory>();
builder.Services.AddScoped<ICenterStructureRepository, SqlCenterStructureRepository>();
builder.Services.AddScoped<ICenterBrandingDirectory, SqlCenterBrandingDirectory>();
builder.Services.AddScoped<ICenterBrandingRepository, SqlCenterBrandingRepository>();
builder.Services.AddScoped<IPlatformCenterDirectory, SqlPlatformCenterDirectory>();
builder.Services.AddScoped<IPlatformCenterRepository, SqlPlatformCenterRepository>();
// Módulos opcionales por centro (ADR 0015, script 0098). Modulos:ActivarTodos solo se admite en desarrollo (ver ModuleOptions.Validate).
builder.Services.Configure<ModuleOptions>(builder.Configuration.GetSection(ModuleOptions.Section));
builder.Services.AddScoped<ICenterModuleRepository, SqlCenterModuleRepository>();
// Zona horaria por centro (script 0109): el catálogo y la zona del ámbito activo, y la corrección por Plataforma.
builder.Services.AddSingleton<CenterZoneCache>();
builder.Services.AddScoped<SqlCenterTimeZones>();
builder.Services.AddScoped<ICenterTimeZoneDirectory>(sp => sp.GetRequiredService<SqlCenterTimeZones>());
builder.Services.AddScoped<ICenterTimeZoneRepository>(sp => sp.GetRequiredService<SqlCenterTimeZones>());
builder.Services.AddScoped<SqlCenterServiceTypes>();
builder.Services.AddScoped<ICenterServiceTypeRepository>(sp => sp.GetRequiredService<SqlCenterServiceTypes>());
builder.Services.AddScoped<ICenterServiceTypeDirectory>(sp => sp.GetRequiredService<SqlCenterServiceTypes>());
builder.Services.AddSingleton<CenterServiceTypeCache>();
builder.Services.AddScoped<IModuleSettings, ModuleSettings>();
builder.Services.AddScoped<IEnvironmentMarker, SqlEnvironmentMarker>();
builder.Services.AddScoped<CenterModuleAccess>();
builder.Services.AddScoped<IAdministrativeAuditDirectory, SqlAdministrativeAuditDirectory>();
builder.Services.AddScoped<ISchedulingDirectory, SqlSchedulingDirectory>();
builder.Services.AddScoped<ISchedulingRepository, SqlSchedulingRepository>();
builder.Services.AddScoped<ISchedulePlanDirectory, SqlSchedulePlanDirectory>();
builder.Services.AddScoped<ISchedulePlanRepository, SqlSchedulePlanRepository>();
builder.Services.AddScoped<IOrganizationDirectory, SqlOrganizationDirectory>();
builder.Services.AddScoped<IOrganizationRepository, SqlOrganizationRepository>();
builder.Services.AddScoped<INursingAssessmentRepository, SqlNursingAssessmentRepository>();
builder.Services.AddScoped<IMedicalAssessmentRepository, SqlMedicalAssessmentRepository>();
builder.Services.AddScoped<IMedicalIndicationRepository, SqlMedicalIndicationRepository>();
builder.Services.AddScoped<IReferenceRangeRepository, SqlReferenceRangeRepository>();
builder.Services.AddScoped<IReferralReportRepository, SqlReferralReportRepository>();
builder.Services.AddScoped<IEmergencyReturnRepository, SqlEmergencyReturnRepository>();
builder.Services.AddScoped<EmergencyReturnApplicationService>();
builder.Services.AddScoped<IAssessmentCorrectionRepository, SqlAssessmentCorrectionRepository>();
// COR-01: ventana de corrección de las valoraciones, global hasta que Administración la configure por centro.
builder.Services.AddSingleton(new AssessmentCorrectionSettings(TimeSpan.FromHours(
    builder.Configuration.GetValue<double?>("Correccion:VentanaHoras")
    ?? throw new InvalidOperationException("Falta Correccion:VentanaHoras en appsettings.json."))));
builder.Services.AddScoped<CorrectNursingAssessment>();
builder.Services.AddScoped<CorrectMedicalAssessment>();
builder.Services.AddScoped<RectifyAssessment>();
builder.Services.AddSingleton<IReferralReportPdfRenderer, ReferralReportPdfRenderer>();
// ADR 0007, incremento I0: sesión con cookie cifrada por Data Protection y validada contra dbo.sesiones en cada petición
// (SessionCookieEvents). La abren el inicio de sesión con contraseña (AccesoController) y con passkey (PasskeyController).
var sessionPolicy = new SessionPolicy(
    TimeSpan.FromMinutes(builder.Configuration.GetValue<int?>("Sesion:InactividadMinutos")
        ?? throw new InvalidOperationException("Falta Sesion:InactividadMinutos en appsettings.json.")),
    TimeSpan.FromHours(builder.Configuration.GetValue<int?>("Sesion:MaximoHoras")
        ?? throw new InvalidOperationException("Falta Sesion:MaximoHoras en appsettings.json.")));
builder.Services.AddSingleton(sessionPolicy);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<ISessionStore, SqlSessionStore>();
builder.Services.AddScoped<SessionCookieEvents>();
builder.Services.AddScoped<ISessionIdentityProvider, CookieSessionIdentityProvider>();
builder.Services.AddScoped<SessionSignIn>();
builder.Services.AddScoped<IAccessEventLog, SqlAccessEventLog>();
builder.Services.AddSingleton<PendingAccessCookie>();
builder.Services.AddSingleton<InvitationCookie>();
builder.Services.AddSingleton<AccessFailureThrottle>();
// Código de acceso por correo para la familia (ADR 0012, pieza 3; script 0121). Apagado por defecto (Acceso:CodigoFamiliarActivo); necesita además la clave del resumen
// (Acceso:CodigoFamiliarClave) y el correo operativo. Falla cerrado: ver FamilyAccessGate y FamilyAccessCodeService.
builder.Services.AddSingleton<FamilyAccessGate>();
// Lo que cambia en Administración, en «Mi cuenta» y en el portal cuando la familia entra con código (correo obligatorio, efectos de cambiarlo, última entrada).
builder.Services.AddSingleton(sp => new FamilyAccessPolicy(sp.GetRequiredService<FamilyAccessGate>().Entry == FamilyEntry.EmailCode));
builder.Services.AddScoped<IFamilyAccessCodeStore>(sp => new SqlFamilyAccessCodeStore(sp.GetRequiredService<SqlConnectionFactory>(), connectionString));
builder.Services.AddScoped(sp => new FamilyAccessCodeService(
    sp.GetRequiredService<IFamilyAccessCodeStore>(), sp.GetRequiredService<IEmailSender>(),
    sp.GetRequiredService<IOptions<CorreoOptions>>().Value.ToSettings(),
    new FamilyAccessCodeKey(sp.GetRequiredService<IOptions<AccesoOptions>>().Value.CodigoFamiliarClave),
    sp.GetRequiredService<TimeProvider>(),
    message => sp.GetRequiredService<ILoggerFactory>().CreateLogger("Correo").LogWarning("{Mensaje}", message)));
// ADR 0007, incremento I2: invitaciones de acceso de un solo uso que entregan Administración y Plataforma.
// Aviso a la dirección anterior cuando Administración cambia el correo con el que entra un familiar (script 0122).
builder.Services.AddScoped<IFamilyEmailChangeLog, SqlFamilyEmailChangeLog>();
builder.Services.AddScoped(sp => new FamilyEmailChangeNoticeService(
    sp.GetRequiredService<IFamilyEmailChangeLog>(), sp.GetRequiredService<IEmailSender>(),
    sp.GetRequiredService<IOptions<CorreoOptions>>().Value.ToSettings(), sp.GetRequiredService<TimeProvider>(),
    message => sp.GetRequiredService<ILoggerFactory>().CreateLogger("Correo").LogWarning("{Mensaje}", message)));
builder.Services.AddScoped<IAccessInvitationRepository, SqlAccessInvitationRepository>();
builder.Services.AddScoped<AccessInvitationsApplicationService>();
builder.Services.AddScoped<IAccountLinkRepository, SqlAccountLinkRepository>();
builder.Services.AddScoped<AccountLinksApplicationService>();
builder.Services.Configure<AccesoOptions>(builder.Configuration.GetSection(AccesoOptions.Section));
builder.Services.Configure<PrivacidadOptions>(builder.Configuration.GetSection(PrivacidadOptions.Section));
// ADR 0007, incremento I1: ASP.NET Core Identity solo para las credenciales (contraseña, bloqueo, TOTP y códigos de recuperación) sobre
// dbo.credenciales; el usuario es la cuenta y su nombre, sujeto_externo. No se usa SignInManager ni su cookie: la sesión es la de I0.
builder.Services.AddIdentityCore<CredentialAccount>(options =>
    {
        options.Password.RequiredLength = AccesoOptions.LongitudMinimaContrasena;
        options.Password.RequireDigit = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireUppercase = false;
        options.Password.RequireNonAlphanumeric = false;
        options.Password.RequiredUniqueChars = 1;
        options.Lockout.MaxFailedAccessAttempts = AccesoOptions.IntentosAntesDeBloquear;
        options.Lockout.DefaultLockoutTimeSpan = AccesoOptions.DuracionBloqueo;
        options.Lockout.AllowedForNewUsers = true;
        // sujeto_externo lo valida Administración al crear la cuenta (0023); aquí no se restringe.
        options.User.AllowedUserNameCharacters = string.Empty;
    })
    .AddUserStore<SqlCredentialStore>()
    .AddTokenProvider<AuthenticatorTokenProvider<CredentialAccount>>(TokenOptions.DefaultAuthenticatorProvider);
builder.Services.AddScoped<ILookupNormalizer, SubjectLookupNormalizer>();
// ADR 0007, incremento I4: passkeys (WebAuthn). Sin SignInManager (AddIdentityCore no registra el manejador): el estado de cada ceremonia
// lo guarda PasskeyStateCookie. El dominio va explícito por entorno (Acceso:PasskeyDominio); vacío, las passkeys están desactivadas.
builder.Services.AddScoped<IPasskeyHandler<CredentialAccount>, PasskeyHandler<CredentialAccount>>();
builder.Services.Configure<IdentityPasskeyOptions>(options =>
{
    var passkeyDomain = builder.Configuration[$"{AccesoOptions.Section}:{nameof(AccesoOptions.PasskeyDominio)}"]?.Trim();
    options.ServerDomain = passkeyDomain;
    options.UserVerificationRequirement = "required";
    options.ResidentKeyRequirement = "required";
    options.ValidateOrigin = context => ValueTask.FromResult(
        !context.CrossOrigin && !string.IsNullOrEmpty(passkeyDomain)
        && PasskeyOrigin.IsAllowed(context.Origin, passkeyDomain, builder.Environment.IsDevelopment()));
});
builder.Services.AddSingleton<PasskeyStateCookie>();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = SessionAuthentication.CookieName;
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.ExpireTimeSpan = sessionPolicy.IdleTimeout;
        options.SlidingExpiration = true;
        options.LoginPath = "/Acceso/Entrar";
        options.EventsType = typeof(SessionCookieEvents);
    });
// Toda pantalla exige sesión salvo las marcadas con [AllowAnonymous] (Inicio, Privacidad, inicio de sesión, passkeys, clave de CJ)
// y los estáticos que no son páginas .html.
builder.Services.AddAuthorization(options =>
    options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(AccesoOptions.RateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "sin-ip",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = context.RequestServices.GetRequiredService<IOptions<AccesoOptions>>().Value.IntentosPorMinuto,
            Window = TimeSpan.FromMinutes(1),
        }));
    // Las respuestas de CJ se guardan solas unos segundos después de cada cambio: holgura de sobra para una persona, pero no para un bucle.
    options.AddPolicy(RespuestasCjController.RateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "sin-ip",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromMinutes(1) }));
    // La entrevista también se guarda sola: el mismo margen.
    options.AddPolicy(EntrevistaTurnoController.RateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "sin-ip",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromMinutes(1) }));
    // «Pregunta a ResidApp» (ADR 0022): una petición por pregunta; holgura para una persona, no para un bucle. La IP solo vive en la memoria del limitador.
    options.AddPolicy(PreguntaResidAppController.RateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "sin-ip",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = context.RequestServices.GetRequiredService<IConfiguration>().GetValue("PendientesCj:Pregunta:PeticionesPorMinuto", 30),
            Window = TimeSpan.FromMinutes(1),
        }));
    // Su micrófono manda audio a Mistral y cuesta dinero: un límite propio y más corto (6 por minuto si el ajuste falta o no es un número). Además, el tope diario.
    options.AddPolicy(PreguntaResidAppController.VozRateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "sin-ip",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = int.TryParse(context.RequestServices.GetRequiredService<IConfiguration>()[PreguntaResidAppController.VozPorMinutoClave], out var porMinuto)
                ? porMinuto : 6,
            Window = TimeSpan.FromMinutes(1),
        }));
    // La ayuda de uso por escrito (ADR 0024): por cuenta, porque en una residencia la IP es la misma para todas. El recuento vive solo en la memoria del limitador.
    options.AddPolicy(AyudaController.RateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirst(SessionAuthentication.SubjectClaim)?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "sin-cuenta",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1) }));
    // La ayuda hablada (ADR 0025) cuesta dinero: por cuenta y más corto que la escrita. Además, el tope diario del centro.
    options.AddPolicy(AyudaHabladaController.RateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirst(SessionAuthentication.SubjectClaim)?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "sin-cuenta",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = int.TryParse(context.RequestServices.GetRequiredService<IConfiguration>()[AyudaHabladaController.PorMinutoClave], out var porMinuto)
                ? Math.Max(1, porMinuto) : 10,
            Window = TimeSpan.FromMinutes(1),
        }));
    // El dictado cuesta dinero y envía audio fuera: se limita por cuenta (la sesión), no por IP, que en una residencia es la misma para todas.
    options.AddPolicy(IaOptions.RateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirst(SessionAuthentication.SubjectClaim)?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "sin-cuenta",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = context.RequestServices.GetRequiredService<IOptions<IaOptions>>().Value.PeticionesPorMinuto,
            Window = TimeSpan.FromMinutes(1),
        }));
});
// Hallazgo A2: fuera de Development todas las cookies llevan Secure (sesión, ámbito, acceso clínico, antiforgery, TempData, clave de CJ).
// En Development se mantiene según la petición, para el perfil local http y el TestServer de las pruebas funcionales.
builder.Services.AddOptions<CookiePolicyOptions>().Configure<IWebHostEnvironment>((options, environment) =>
    options.Secure = environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always);
// App Service termina el TLS en su balanceador, que llega desde redes privadas: sin esto la app no sabría que la petición era HTTPS
// (documentación de App Service, «Detect HTTPS session»), no enviaría HSTS y el límite de intentos contaría a todos como una sola IP.
// En Linux llega además desde la red de enlace local (medido en Azure dev el 2026-10-21: ::ffff:169.254.130.1), que la documentación no cita.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    foreach (var network in new[] { "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "169.254.0.0/16",
                 "::ffff:10.0.0.0/104", "::ffff:172.16.0.0/108", "::ffff:192.168.0.0/112", "::ffff:169.254.0.0/112" })
    {
        options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
    }
});
// La clave de los documentos de CJ (/pendientes-cj): un freno para el desarrollo, ver PendientesCjAccess.
builder.Services.AddSingleton<PendientesCjAccess>();
// Las respuestas que CJ da en esos documentos: un JSON por documento en el disco del servidor (ver RespuestasCjStore).
builder.Services.AddSingleton<RespuestasCjStore>();
// El aviso a Orlando de que CJ ha respondido: un correo cuando CJ deja de cambiar cosas (PendientesCj:AvisarA, ajuste de la Web App). Sin él no hace nada.
builder.Services.AddHostedService<AvisoRespuestasCjWorker>();
// El aviso a CJ de que ingeniería ha dejado notas nuevas en sus documentos: un correo por despliegue (PendientesCj:AvisarACj, ajuste de la Web App). Sin él no hace nada.
builder.Services.AddHostedService<AvisoNotasCjWorker>();
// La entrevista «Cuéntanos cómo es tu turno» (/entrevista-turno): dos claves propias, ninguna en el repositorio, y sus respuestas en el disco del servidor
// (docs/entrevista-turno/README.md; lectura de privacidad en docs/privacidad/entrevista-turno-lectura-dpo.md).
builder.Services.AddSingleton<EntrevistaTurnoAccess>();
builder.Services.AddSingleton<EntrevistaTurnoStore>();
// Guía por perfil (/Guia): las fichas están en Guia/*.json, junto al resto de ficheros de la web (se publican con ella).
builder.Services.AddSingleton(sp => GuiaCatalogo.Cargar(Path.Combine(sp.GetRequiredService<IWebHostEnvironment>().ContentRootPath, "Guia")));
// «Pregunta a ResidApp» en Documentos de CJ (ADR 0022): el buscador de la Guía y el catálogo cerrado contestan sin IA; lo que se guarda al dar la opinión va en
// una subcarpeta propia de las respuestas de CJ, con su purga diaria (ver PreguntaResidAppController).
builder.Services.AddSingleton<BuscadorGuia>();
builder.Services.AddSingleton(sp => new CatalogoDocumentosCj(sp.GetRequiredService<RespuestasCjStore>(), Path.Combine(AppContext.BaseDirectory, "pendientes-cj")));
builder.Services.AddSingleton<PreguntasGuardadasStore>();
builder.Services.AddHostedService<PreguntasGuardadasPurgaWorker>();
// La ayuda de uso por escrito para Auxiliar y Enfermería (/Ayuda; ADR 0024): sin IA, sobre las mismas fichas y sin guardar nada.
builder.Services.AddSingleton<BuscadorAyuda>();
builder.Services.AddSingleton<AyudaDeUso>();
builder.Services.AddSingleton<AyudaHablada>();
// Documentos de Plataforma (/Plataforma/Documentos): páginas HTML en Documentos/, se sirven solo a ese perfil (ver DocumentosCatalogo).
builder.Services.AddSingleton(sp => DocumentosCatalogo.Cargar(Path.Combine(sp.GetRequiredService<IWebHostEnvironment>().ContentRootPath, "Documentos")));

builder.Services.AddScoped<CreateResident>();
builder.Services.AddScoped<SignBaseline>();
// Declaración de acceso clínico de Dirección (CJ, 2026-10-06): 1 hora, global hasta que se ajuste por centro.
builder.Services.AddSingleton(new ClinicalAccessSettings(
    builder.Configuration.GetValue<int?>("AccesoClinico:DuracionMinutos")
    ?? throw new InvalidOperationException("Falta AccesoClinico:DuracionMinutos en appsettings.json.")));
builder.Services.AddScoped<ReadDirectionBaseline>();
builder.Services.AddScoped<DownloadDirectionReferralReport>();
builder.Services.AddScoped<ClinicalAccessDeclarations>();
builder.Services.AddScoped<TransferHistoryAccess>();
builder.Services.AddScoped<ListActiveProfileScopes>();
builder.Services.AddScoped<ListActiveScopeUnits>();
builder.Services.AddScoped<ListActiveScopeLocations>();
builder.Services.AddScoped<ILocationOptionsDirectory, SqlLocationOptionsDirectory>();
builder.Services.AddScoped<ListActiveScopePermissions>();
builder.Services.AddScoped<CreateBaselineDraft>();
builder.Services.AddScoped<LoadBaselineDraft>();
builder.Services.AddScoped<SaveBaselineDraftArea>();
builder.Services.AddScoped<SaveBaselineDraftBarthel>();
builder.Services.AddScoped<CancelBaselineDraft>();
builder.Services.AddScoped<ResidentBaselineApplicationService>();

builder.Services.AddScoped<ListAssignedResidents>();
builder.Services.AddScoped<FindAssignedResident>();
builder.Services.AddScoped<ReadCurrentBaseline>();
builder.Services.AddScoped<ReadDraftCancelledNotice>();
builder.Services.AddScoped<RegisterDailyClosure>();
builder.Services.AddScoped<RegisterDailyChange>();
builder.Services.AddScoped<SuggestDailyChangeFromVoice>();
builder.Services.AddScoped<AuxiliarApplicationService>();

// IA (ADR 0011): un solo proveedor autorizado (Mistral) detrás de dos puertos. Sin IA:Mistral:ApiKey el dictado está desactivado.
builder.Services.Configure<IaOptions>(builder.Configuration.GetSection(IaOptions.Section));
builder.Services.AddHttpClient<MistralClient>((services, client) =>
{
    var options = services.GetRequiredService<IOptions<IaOptions>>().Value;
    // La misma regla de «entorno de desarrollo» que los módulos y el acceso de la familia.
    var development = services.GetRequiredService<IWebHostEnvironment>().IsDevelopment()
        || string.Equals(services.GetRequiredService<IConfiguration>()[ModuleOptions.EnvironmentTypeKey], ModuleOptions.DevelopmentType, StringComparison.Ordinal);
    client.BaseAddress = new Uri(options.Mistral.Direccion(development));
    client.Timeout = TimeSpan.FromSeconds(options.Mistral.TiempoEsperaSegundos);
    if (!string.IsNullOrWhiteSpace(options.Mistral.ApiKey))
    {
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", options.Mistral.ApiKey);
    }
})
// Sin seguir redirecciones: una respuesta 307 o 308 volvería a mandar el audio a otro sitio.
.ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
builder.Services.AddTransient<ISpeechTranscriber>(services => services.GetRequiredService<MistralClient>());
builder.Services.AddTransient<IStructuredGenerator>(services => services.GetRequiredService<MistralClient>());

// El micrófono de «Pregunta a ResidApp» (ADR 0022, paso 3): su propio cliente, su clave (IA__Pregunta__ApiKey) y siempre la dirección europea, en cualquier entorno. No usa
// nada del dictado: quitar una clave no apaga lo del otro. Lo enciende un interruptor de la página (PreguntaResidAppController).
builder.Services.Configure<PreguntaVozOptions>(builder.Configuration.GetSection(PreguntaVozOptions.Section));
builder.Services.AddHttpClient<PreguntaVoz>((services, client) =>
{
    var options = services.GetRequiredService<IOptions<PreguntaVozOptions>>().Value;
    client.BaseAddress = new Uri(PreguntaVozOptions.Direccion);
    client.Timeout = TimeSpan.FromSeconds(options.TiempoEsperaSegundos);
    if (!string.IsNullOrWhiteSpace(options.ApiKey))
    {
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", options.ApiKey);
    }
})
// Sin seguir redirecciones, como el dictado: una 307 o 308 volvería a mandar el audio a otro sitio.
.ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
builder.Services.AddSingleton<TopeDiarioVoz>();
// La ayuda hablada de Auxiliar y Enfermería (ADR 0025, paso 1): otro cliente, con su clave (IA__Ayuda__ApiKey) y siempre la dirección europea. Sin esa clave no se ofrece a nadie.
builder.Services.Configure<AyudaVozOptions>(builder.Configuration.GetSection(AyudaVozOptions.Section));
builder.Services.AddHttpClient<AyudaVoz>((services, client) =>
{
    var options = services.GetRequiredService<IOptions<AyudaVozOptions>>().Value;
    client.BaseAddress = new Uri(PreguntaVozOptions.Direccion);
    client.Timeout = TimeSpan.FromSeconds(options.TiempoEsperaSegundos);
    if (!string.IsNullOrWhiteSpace(options.ApiKey))
    {
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", options.ApiKey);
    }
})
.ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
builder.Services.AddSingleton<TopeAyudaHablada>();
// Las respuestas con IA de «Pregunta a ResidApp» (ADR 0023): otro cliente de la página, con su misma clave y siempre la dirección europea. Las enciende su propio interruptor.
builder.Services.Configure<PreguntaTextoOptions>(builder.Configuration.GetSection(PreguntaVozOptions.Section));
builder.Services.AddHttpClient<PreguntaTexto>((services, client) =>
{
    var options = services.GetRequiredService<IOptions<PreguntaTextoOptions>>().Value;
    client.BaseAddress = new Uri(PreguntaVozOptions.Direccion);
    client.Timeout = TimeSpan.FromSeconds(options.TiempoEsperaSegundos);
    if (!string.IsNullOrWhiteSpace(options.ApiKey))
    {
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", options.ApiKey);
    }
})
.ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
builder.Services.AddSingleton<DocumentosUsuario>();
builder.Services.AddSingleton<RespondedorIa>();
builder.Services.AddSingleton<TopeIa>();
builder.Services.AddScoped<IVoiceDictationAudit, SqlVoiceDictationAudit>();

// Correo (ADR 0012): Azure Communication Services Email detrás de IEmailSender. Apagado por defecto: sin Correo:Activo, la cadena de conexión
// (Correo__CadenaConexion), la dirección base y los destinos permitidos, la aplicación no reserva ni envía nada.
builder.Services.Configure<CorreoOptions>(builder.Configuration.GetSection(CorreoOptions.Section));
builder.Services.AddScoped<IEmailSender, AzureEmailSender>();
builder.Services.AddScoped<IProposalNoticeStore, SqlProposalNoticeStore>();
builder.Services.AddScoped(services => new ProposalNoticeService(
    services.GetRequiredService<IProposalNoticeStore>(), services.GetRequiredService<IEmailSender>(),
    services.GetRequiredService<IOptions<CorreoOptions>>().Value.ToSettings(),
    message => services.GetRequiredService<ILoggerFactory>().CreateLogger("Correo").LogWarning("{Mensaje}", message)));

// Aviso de cambio de cita (ADR 0012): se reserva al reprogramar o cancelar Administración y la tarea programada de la aplicación lo envía unos minutos después.
// Apagado por defecto: además de Correo:Activo hace falta Correo:AvisoCambioCita. «Siempre activo» en la Web App, para que la tarea no se duerma.
builder.Services.AddScoped<IChangeNoticeStore, SqlChangeNoticeStore>();
builder.Services.AddScoped(services => new ChangeNoticeService(
    services.GetRequiredService<IChangeNoticeStore>(), services.GetRequiredService<IEmailSender>(),
    services.GetRequiredService<IOptions<CorreoOptions>>().Value.ToSettings(),
    message => services.GetRequiredService<ILoggerFactory>().CreateLogger("Correo").LogWarning("{Mensaje}", message)));
// La tarea no tiene a nadie conectado y, con el usuario limitado de la aplicación, la seguridad por filas no le dejaría ver nada: usa su propio usuario de base de datos
// (ConnectionStrings:ResidAppTareas, miembro del rol residapp_tareas; script 0083 y database/seguridad/crear_usuario_tarea_azure.sql). Sin él usa la cadena principal, que
// en local y en las pruebas es db_owner y ve todo.
var tasksConnectionString = builder.Configuration.GetConnectionString("ResidAppTareas");
builder.Services.AddSingleton(new ChangeNoticeTaskIdentity(tasksConnectionString is not null));
// El latido de todas las tareas (Plataforma «Operación técnica», script 0143) lo escribe la conexión PRINCIPAL sin contexto de ámbito, no la de la tarea: así puede decir que la
// conexión de la tarea no tiene su rol, y residapp_tareas no recibe ningún permiso nuevo. La hora de arranque es la de «Operación técnica».
builder.Services.AddSingleton<ITaskHeartbeatWriter>(new SqlTaskHeartbeatWriter(new SqlConnectionFactory(connectionString)));
builder.Services.AddSingleton<TaskHeartbeatRecorder>();
builder.Services.AddSingleton(new ServiceStart(DateTimeOffset.UtcNow));
builder.Services.AddKeyedScoped<IChangeNoticeStore>(
    ChangeNoticeWorker.ServiceKey, (_, _) => new SqlChangeNoticeStore(new SqlConnectionFactory(tasksConnectionString ?? connectionString)));
builder.Services.AddKeyedScoped<ChangeNoticeService>(ChangeNoticeWorker.ServiceKey, (services, _) => new ChangeNoticeService(
    services.GetRequiredKeyedService<IChangeNoticeStore>(ChangeNoticeWorker.ServiceKey), services.GetRequiredService<IEmailSender>(),
    services.GetRequiredService<IOptions<CorreoOptions>>().Value.ToSettings(),
    message => services.GetRequiredService<ILoggerFactory>().CreateLogger("Correo").LogWarning("{Mensaje}", message)));
builder.Services.AddHostedService<ChangeNoticeWorker>();
// Recordatorio de cita del día antes (ADR 0012): lo dispara el reloj, no una persona. Apagado por defecto (Correo:Activo y Correo:RecordatorioCita). Usa la misma conexión propia de la
// tarea: la base reserva las filas con un procedimiento (script 0092) porque el rol no puede insertar en el registro.
builder.Services.AddKeyedScoped<IReminderStore>(
    ChangeNoticeWorker.ServiceKey, (_, _) => new SqlReminderStore(new SqlConnectionFactory(tasksConnectionString ?? connectionString)));
builder.Services.AddKeyedScoped<ReminderService>(ChangeNoticeWorker.ServiceKey, (services, _) => new ReminderService(
    services.GetRequiredKeyedService<IReminderStore>(ChangeNoticeWorker.ServiceKey), services.GetRequiredService<IEmailSender>(),
    services.GetRequiredService<IOptions<CorreoOptions>>().Value.ToSettings(),
    message => services.GetRequiredService<ILoggerFactory>().CreateLogger("Correo").LogWarning("{Mensaje}", message)));
builder.Services.AddHostedService<ReminderWorker>();
// Avisos de citas externas a la familia (PR 6; script 0105): 7 días antes, la víspera y, a los 2 días, solo si sigue sin cubrir. Apagados por defecto (Correo:Activo y Correo:AvisoCitaExterna, y el interruptor de cada
// centro). Misma conexión propia de la tarea: la base reserva y comprueba con procedimientos porque el rol no puede insertar ni leer los datos de la cita.
builder.Services.AddKeyedScoped<IExternalNoticeStore>(
    ChangeNoticeWorker.ServiceKey, (_, _) => new SqlExternalNoticeStore(new SqlConnectionFactory(tasksConnectionString ?? connectionString)));
builder.Services.AddKeyedScoped<ExternalNoticeService>(ChangeNoticeWorker.ServiceKey, (services, _) => new ExternalNoticeService(
    services.GetRequiredKeyedService<IExternalNoticeStore>(ChangeNoticeWorker.ServiceKey), services.GetRequiredService<IEmailSender>(),
    services.GetRequiredService<IOptions<CorreoOptions>>().Value.ToSettings(),
    message => services.GetRequiredService<ILoggerFactory>().CreateLogger("Correo").LogWarning("{Mensaje}", message)));
builder.Services.AddHostedService<ExternalNoticeWorker>();
// La purga del registro de envíos (script 0085) usa la misma conexión propia de la tarea: el rol solo puede ejecutar el procedimiento que borra lo de más de 12 meses.
builder.Services.AddScoped<IEmailLogPurge>(_ => new SqlEmailLogPurge(new SqlConnectionFactory(tasksConnectionString ?? connectionString)));
builder.Services.AddHostedService<EmailLogPurgeWorker>();
// La purga de los códigos de acceso de la familia (script 0121), con la misma conexión propia de la tarea.
builder.Services.AddScoped<IAccessCodePurge>(_ => new SqlAccessCodePurge(new SqlConnectionFactory(tasksConnectionString ?? connectionString)));
builder.Services.AddHostedService<AccessCodePurgeWorker>();
// El cierre de los avisos que quedaron PENDIENTE (script 0089): el rol solo puede ejecutar el procedimiento que los marca FALLIDO / RESULTADO_DESCONOCIDO.
builder.Services.AddScoped<IUnresolvedNoticeCloser>(_ => new SqlUnresolvedNoticeCloser(new SqlConnectionFactory(tasksConnectionString ?? connectionString)));
builder.Services.AddHostedService<UnresolvedNoticeWorker>();
// El cierre de las sesiones que dejaron de valer sin que nadie las cerrara (script 0144): el rol solo puede ejecutar el procedimiento, que las cierra con la hora en que dejaron
// de valer. La inactividad se la pasa la tarea, de la misma SessionPolicy que valida cada petición.
builder.Services.AddScoped<IEndedSessionCloser>(_ => new SqlEndedSessionCloser(new SqlConnectionFactory(tasksConnectionString ?? connectionString)));
builder.Services.AddHostedService<SessionCloseWorker>();

builder.Services.AddScoped<ListScopeResidents>();
builder.Services.AddScoped<FindScopeResident>();
builder.Services.AddScoped<FindEmergencyContact>();
builder.Services.AddScoped<IMilestoneFactDirectory>(sp => sp.GetRequiredService<IChangeInboxDirectory>());
builder.Services.AddScoped<IProcessDeadlineRepository, SqlProcessDeadlineRepository>();
builder.Services.AddScoped<ProcessDeadlinesApplicationService>();
builder.Services.AddScoped<ListMilestoneWarnings>();
builder.Services.AddScoped<RegisterClinicalEvent>();
builder.Services.AddScoped<ListPendingChanges>();
builder.Services.AddScoped<FindPendingChangeDetail>();
builder.Services.AddScoped<StartNursingAssessment>();
builder.Services.AddScoped<SaveNursingAssessment>();
builder.Services.AddScoped<CloseClinicalEvent>();
builder.Services.AddScoped<IDischargeClosureDirectory, SqlDischargeClosureDirectory>();
builder.Services.AddScoped<IDischargeClosureRepository, SqlDischargeClosureRepository>();
builder.Services.AddScoped<DischargeClosures>();
builder.Services.AddScoped<ListPendingFamilyCommunications>();
builder.Services.AddScoped<StartFollowUp>();
builder.Services.AddScoped<RecordFollowUpAction>();
builder.Services.AddScoped<ListFollowUps>();
builder.Services.AddScoped<ListOpenEscalations>();
builder.Services.AddScoped<ListOpenEvents>();
builder.Services.AddScoped<ListTransferTeams>();
builder.Services.AddScoped<ITransferTeamDirectory, SqlTransferTeamDirectory>();
builder.Services.AddScoped<EscalateClinicalEvent>();
builder.Services.AddScoped<ListPendingIndications>();
builder.Services.AddScoped<ListEventsReadyToClose>();
builder.Services.AddScoped<ListSuspensionClosures>();
builder.Services.AddScoped<ReviewBaselineYearly>();
builder.Services.AddScoped<RecordIndicationProgress>();
builder.Services.AddScoped<ListClosedEvents>();
builder.Services.AddScoped<ReadBaselineHistory>();
builder.Services.AddScoped<ReadResidentTimeline>();
builder.Services.AddScoped<EnfermeriaApplicationService>();

builder.Services.AddScoped<ListEscalations>();
builder.Services.AddScoped<FindEscalationDetail>();
builder.Services.AddScoped<StartMedicalAssessment>();
builder.Services.AddScoped<SaveMedicalAssessment>();
builder.Services.AddScoped<RegisterMedicalIndication>();
builder.Services.AddScoped<ListMedicalIndications>();
builder.Services.AddScoped<CloseMedicalEvent>();
builder.Services.AddScoped<StartMedicalFollowUp>();
builder.Services.AddScoped<RecordMedicalFollowUpAction>();
builder.Services.AddScoped<ListMedicalFollowUps>();
builder.Services.AddScoped<ActivateUrgentProtocol>();
builder.Services.AddScoped<RecordUrgentProtocolEntry>();
builder.Services.AddScoped<ListUrgentProtocols>();
builder.Services.AddScoped<ActivateMedicalUrgentProtocol>();
builder.Services.AddScoped<RecordMedicalUrgentProtocolEntry>();
builder.Services.AddScoped<ListMedicalUrgentProtocols>();
builder.Services.AddScoped<SignReferralReport>();
builder.Services.AddScoped<RecordFamilyCallAttempt>();
builder.Services.AddScoped<SignMedicalReferralReport>();
builder.Services.AddScoped<RecordMedicalFamilyCallAttempt>();
builder.Services.AddScoped<FindResidentIdentification>();
builder.Services.AddScoped<DownloadReferralReport>();
builder.Services.AddScoped<MedicinaApplicationService>();
builder.Services.AddScoped<DireccionApplicationService>();
builder.Services.AddScoped<AdministrationAccessResolver>();
builder.Services.AddScoped<AdministracionApplicationService>();
builder.Services.AddScoped<ResidentTransferApplicationService>();
builder.Services.AddScoped<ResidentStatusApplicationService>();
builder.Services.AddScoped<ResidentPhotoApplicationService>();
builder.Services.AddScoped<HealthBackgroundApplicationService>();
builder.Services.AddScoped<ExternalAppointmentsApplicationService>();
builder.Services.AddScoped<ExternalAppointmentFamilySettingsApplicationService>();
builder.Services.AddScoped<AttendanceApplicationService>();
builder.Services.AddScoped<StaffScheduleApplicationService>();
builder.Services.AddScoped<DayShiftsApplicationService>();
builder.Services.AddScoped<AttendanceRectificationApplicationService>();
builder.Services.AddScoped<ReturnHomeApplicationService>();
builder.Services.AddScoped<ResidApp.Web.Security.AttendanceReadOnlyProbe>();
builder.Services.AddScoped<ResidApp.Web.Security.ServiceLabelProbe>();
builder.Services.AddScoped<FamilyExternalAppointmentsApplicationService>();
builder.Services.AddScoped<SqlAdministrationScope>();
builder.Services.AddScoped<IAdministrationScopeDirectory>(sp => sp.GetRequiredService<SqlAdministrationScope>());
builder.Services.AddScoped<IAdministrationScopeRepository>(sp => sp.GetRequiredService<SqlAdministrationScope>());
builder.Services.AddScoped<AdministrationScopeApplicationService>();
builder.Services.AddScoped<SqlFamilyCommunicationPublication>();
builder.Services.AddScoped<IFamilyCommunicationDirectory>(sp => sp.GetRequiredService<SqlFamilyCommunicationPublication>());
builder.Services.AddScoped<IFamilyCommunicationPublisher>(sp => sp.GetRequiredService<SqlFamilyCommunicationPublication>());
builder.Services.AddScoped<IFamilyCommunicationAmender>(sp => sp.GetRequiredService<SqlFamilyCommunicationPublication>());
builder.Services.AddScoped<FamilyCommunicationPublicationApplicationService>();
builder.Services.AddScoped<IFamilyCommunicationScheduleRepository, SqlFamilyCommunicationScheduleRepository>();
builder.Services.AddScoped<FamilyCommunicationScheduleApplicationService>();
builder.Services.AddScoped<IFamilyCommunicationCorrector, SqlFamilyCommunicationCorrection>();
builder.Services.AddScoped<CorrectFamilyCommunication>();
builder.Services.AddScoped<IFamilyPortalReader, SqlFamilyPortalReader>();
builder.Services.AddScoped<FamilyPortalApplicationService>();
builder.Services.AddScoped<IFamilyAppointments, SqlFamilyAppointments>();
builder.Services.AddScoped<FamilyAppointmentsApplicationService>();
builder.Services.AddScoped<IAppointmentServiceRepository, SqlAppointmentServiceRepository>();
builder.Services.AddScoped<AppointmentServiceApplicationService>();
builder.Services.AddScoped<IFamilyAppointmentRequests, SqlFamilyAppointmentRequests>();
builder.Services.AddScoped<FamilyAppointmentRequestsApplicationService>();
builder.Services.AddScoped<IAppointmentRequestRepository, SqlAppointmentRequestRepository>();
builder.Services.AddScoped<AppointmentRequestsApplicationService>();
builder.Services.AddScoped<IAdministrationOverviewReader, SqlAdministrationOverview>();
builder.Services.AddScoped<AdministrationOverviewApplicationService>();
builder.Services.AddScoped<IAdministrationDashboardReader, SqlAdministrationDashboard>();
builder.Services.AddScoped<AdministrationDashboardApplicationService>();
builder.Services.AddScoped<ICenterLayoutDirectory, SqlCenterLayoutDirectory>();
builder.Services.AddScoped<ICenterLayoutRepository, SqlCenterLayoutRepository>();
builder.Services.AddScoped<AdministracionEstructuraApplicationService>();
builder.Services.AddScoped<AdministracionCentroApplicationService>();
// Importación y exportación por ficheros (ADR 0010).
builder.Services.AddSingleton<ITableFileReader, ExcelTableFileReader>();
builder.Services.AddScoped<IExchangeDirectory, SqlExchangeDirectory>();
builder.Services.AddScoped<IExchangeRepository, SqlExchangeRepository>();
builder.Services.AddScoped<AdministracionIntercambioApplicationService>();
builder.Services.AddScoped<AdministracionTurnosApplicationService>();
builder.Services.AddScoped<AdministracionOrganigramaApplicationService>();
builder.Services.AddScoped<OrganigramaApplicationService>();
builder.Services.AddScoped<PlatformApplicationService>();
builder.Services.AddScoped<IPlatformDashboardReader, SqlPlatformDashboard>();
builder.Services.AddScoped<PlatformDashboardApplicationService>();
builder.Services.AddScoped<IPlatformOperationsReader, SqlPlatformOperations>();
builder.Services.AddScoped<PlatformOperationsApplicationService>();

builder.Services.AddScoped<ReferenceRangesApplicationService>();

// Fechas y números siempre en es-ES, sea cual sea la cultura del servidor: en el contenedor Linux de Azure
// es la invariante y las fechas salían como MM/dd/yyyy. Es la única cultura admitida, así que el
// Accept-Language del navegador no la cambia. Los patrones cortos se fijan porque ICU (Linux) usa
// d/M/yyyy H:mm y Windows dd/MM/yyyy HH:mm.
var spanish = new CultureInfo("es-ES");
spanish.DateTimeFormat.ShortDatePattern = "dd/MM/yyyy";
spanish.DateTimeFormat.ShortTimePattern = "HH:mm";
spanish = CultureInfo.ReadOnly(spanish);
builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    options.DefaultRequestCulture = new RequestCulture(spanish);
    options.SupportedCultures = [spanish];
    options.SupportedUICultures = [spanish];
    options.ApplyCurrentCultureToResponseHeaders = true;
});

var app = builder.Build();

// A4 de seguridad: el runner convierte toda excepción en un mensaje genérico; esto deja constancia técnica (sin datos personales; un acceso denegado
// lleva la sesión, que es un número aleatorio, y el centro que declara la cookie del ámbito activo).
var requestAccessor = app.Services.GetRequiredService<IHttpContextAccessor>();
TechnicalFailureLog.Register(app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("ResidApp.Fallos"), () =>
    requestAccessor.HttpContext is { } http
        ? new TechnicalFailureLog.RequestContext(SessionAuthentication.SessionId(http.User), ActiveProfileScopeCookie.Read(http.Request)?.CenterId)
        : null);
// Fallos de lectura: la petición recuerda que algo ha fallado, para que una vuelta a otra pantalla lo diga (UnreadRedirectNoticeFilter).
var logFailure = ResidApp.Application.Errors.ApplicationResultRunner.FailureObserver;
ResidApp.Application.Errors.ApplicationResultRunner.FailureObserver = (error, failure) =>
{
    UnreadRedirectNoticeFilter.Record(requestAccessor.HttpContext, failure);
    logFailure?.Invoke(error, failure);
};

// La zona del servidor tiene que ser Europe/Madrid (la de Plataforma y la de los centros sin zona elegida): si no, en producción no arranca y en desarrollo avisa.
ServerTimeZone.Verify(app.Environment, app.Logger);
// El servidor tiene que conocer todas las zonas activas del catálogo: si no, un centro vería las horas en la zona de la península (en producción no arranca).
await CatalogZoneVerifier.VerifyAsync(app.Services, app.Environment, app.Logger);
// Código de la familia encendido sin lo que necesita: la aplicación arranca, la familia no entra y se dice por qué.
var accessSettings = app.Services.GetRequiredService<IOptions<AccesoOptions>>().Value;
if (accessSettings.CodigoFamiliarActivo
    && (!new FamilyAccessCodeKey(accessSettings.CodigoFamiliarClave).IsUsable || !app.Services.GetRequiredService<IOptions<CorreoOptions>>().Value.Operativo))
{
    app.Logger.LogError(
        "Acceso:CodigoFamiliarActivo está encendido, pero falta Acceso:CodigoFamiliarClave (32 caracteres o más) o el correo no está operativo: las familias no podrán entrar.");
}
// Un proveedor de IA que no esté en la lista autorizada (ADR 0011) impide arrancar.
IaOptions.Validate(app.Services.GetRequiredService<IOptions<IaOptions>>().Value);
// Módulos con todo activo solo en un entorno que declara ser de desarrollo; un entorno desconocido cuenta como producción y no arranca (ADR 0015).
ModuleOptions.Validate(
    app.Services.GetRequiredService<IOptions<ModuleOptions>>().Value, app.Environment.IsDevelopment(), builder.Configuration[ModuleOptions.EnvironmentTypeKey]);

// Configure the HTTP request pipeline.
app.UseForwardedHeaders();
// Cabeceras de seguridad y política de contenido (M3). Seguridad:CspSoloInforme=true la deja solo en modo aviso, sin bloquear nada.
// Un valor que no sea true/false (por ejemplo «1») no tumba el arranque: se queda en el modo seguro, que es bloquear.
app.UseSecurityHeaders(bool.TryParse(builder.Configuration["Seguridad:CspSoloInforme"], out var cspSoloInforme) && cspSoloInforme);
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // La redirección de HTTP a HTTPS la hace App Service (httpsOnly, que fija el CI); aquí solo se pide al navegador que no vuelva a HTTP.
    app.UseHsts();
}
app.UseCookiePolicy();
app.UseRequestLocalization();
// Los documentos de CJ (y sus respuestas) piden la clave: sin ella, las páginas redirigen al formulario y los .json dan 401 (el script de
// cada documento lo ignora en silencio). Va antes de servir los estáticos.
app.UseWhen(context => context.Request.Path.StartsWithSegments(PendientesCjAccess.Prefix), branch => branch.Use(async (context, next) =>
{
    if (context.RequestServices.GetRequiredService<PendientesCjAccess>().HasAccess(context.Request))
    {
        await next(context);
    }
    else if (context.Request.Path.Value!.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
        || context.Request.Path.StartsWithSegments(PendientesCjAccess.Prefix + "/api"))
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
    }
    else
    {
        context.Response.Redirect("/AccesoCj?returnUrl=" + Uri.EscapeDataString(context.Request.Path + context.Request.QueryString));
    }
}));
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(Path.Combine(AppContext.BaseDirectory, "pendientes-cj")),
    RequestPath = "/pendientes-cj"
});
// La entrevista pide la clave de la persona que contesta (la lectura de Orlando lleva su propia clave en una cabecera y la comprueba el controlador). Nada se guarda en la
// caché del navegador ni lo indexan los buscadores.
app.UseWhen(context => context.Request.Path.StartsWithSegments(EntrevistaTurnoAccess.Prefix), branch => branch.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
    {
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        return Task.CompletedTask;
    });
    if (context.Request.Path.StartsWithSegments(EntrevistaTurnoAccess.Prefix + "/api/lectura")
        || context.RequestServices.GetRequiredService<EntrevistaTurnoAccess>().HasAccess(context.Request))
    {
        await next(context);
    }
    else if (context.Request.Path.StartsWithSegments(EntrevistaTurnoAccess.Prefix + "/api"))
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
    }
    else
    {
        context.Response.Redirect("/AccesoEntrevista?returnUrl=" + Uri.EscapeDataString(context.Request.Path + context.Request.QueryString));
    }
}));
// Solo si el paquete la lleva: producción no la llevará (ADR 0014), y un PhysicalFileProvider sobre una carpeta que no existe impide arrancar.
var entrevistaTurnoFolder = Path.Combine(AppContext.BaseDirectory, "entrevista-turno");
if (Directory.Exists(entrevistaTurnoFolder))
{
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(entrevistaTurnoFolder),
        RequestPath = EntrevistaTurnoAccess.Prefix
    });
}
app.UseRouting();

app.UseAuthentication();
// Después de autenticar: la política del dictado limita por cuenta y necesita saber quién es (las de acceso, por IP, no).
app.UseRateLimiter();
app.UseAuthorization();
// La zona horaria del centro del ámbito activo para toda la petición (CenterTime): vistas, casos de uso y repositorios muestran y calculan con ella.
app.UseMiddleware<CenterTimeMiddleware>();
// El tipo de servicio del centro del ámbito activo para toda la petición (CurrentCenterService, ADR 0017): etiqueta, rótulos de ubicación y lo que se oculta en un Centro de Día.
app.UseMiddleware<CenterServiceTypeMiddleware>();

// Con la política global, los estáticos (CSS, JS, manifest.json, sw.js) también pedirían sesión. Las páginas .html (Flujo de trabajo y Acceso y sesión) sí la piden,
// como el Manual y la Guía por perfil: la documentación solo la ve quien tiene cuenta (decisión de Orlando, 2026-12-15).
app.MapStaticAssets().Add(endpoint =>
{
    if (!((RouteEndpointBuilder)endpoint).RoutePattern.RawText!.Contains(".html", StringComparison.OrdinalIgnoreCase))
    {
        endpoint.Metadata.Add(new AllowAnonymousAttribute());
    }
});
// Un documento de CJ que ya no existe da 404, no el inicio de sesión de la app: esa carpeta tiene su propia clave.
app.MapFallback("/pendientes-cj/{**path}", () => Results.NotFound()).AllowAnonymous();
app.MapFallback("/entrevista-turno/{**path}", () => Results.NotFound()).AllowAnonymous();
// Comprobación de salud del health check de App Service (fase 1 de Operación técnica; docs/privacidad/operacion-tecnica-plataforma-lectura-dpo.md, apartado 6):
// solo dice que el proceso responde. Anónima y sin detalle (ni versión, ni componentes, ni tiempos). ShortCircuit la contesta nada más enrutar: sin sesión, sin cookies,
// sin límites ni middlewares del centro, y sin tocar la base. La base se mira en la pantalla de Plataforma: si una base lenta tumbara /healthz, App Service
// sustituiría una web que sí funciona.
app.MapGet("/healthz", () => Results.Text("ok")).AllowAnonymous().ShortCircuit();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();


app.Run();

/// <summary>Marca requerida por WebApplicationFactory&lt;Program&gt; (ResidApp.FunctionalTests): sin esta
/// declaración parcial, el Program implícito de los top-level statements no es accesible desde otro
/// ensamblado.</summary>
public partial class Program;
