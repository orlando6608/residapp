# ADR 0007 — Proveedor de identidad productivo

> **Citas a `archivados/…`:** esos documentos de CJ se retiraron del repositorio el 2026-11-11 (son citas históricas). Para leer uno tal como estaba: `git show 571c6cb:docs/pendientes-cj/archivados/<documento>` (ver `docs/pendientes-cj/README.md`, «Citas a `archivados/…` en otros documentos»).

Estado: **aceptada en lo técnico** el 2026-10-21 (decisión de Orlando, que hace de responsable de Seguridad). Las puertas del responsable de
protección de datos (DPO) quedan abiertas hasta tener residencia piloto: la residencia es la responsable del tratamiento y ResidApp, la
encargada. Sustituye a la propuesta del 2026-10-04, que elegía Microsoft Entra External ID.

## Contexto

Hasta el 2026-10-21 la sesión era `DevSessionIdentityProvider`: una cookie con el `sujeto_externo` en claro que se escribía en
`/DevAuth/Login`, sin contraseña. No era autenticación, y en Azure dev cualquiera podía fabricar esa cookie y entrar como cualquier cuenta,
incluida Plataforma (hallazgo C1 de `docs/seguridad/hallazgos.md`). Bloquea el Portal Familiar real, «Mi cuenta» (ADM-30), las invitaciones,
la importación de usuarios (ADR 0010), una API de integración y cualquier uso con datos reales (AUTH-04).

Lo que fija la aplicación:

- **El puerto ya existe:** `ISessionIdentityProvider` solo devuelve `VerifiedIdentity(ExternalSubject)`. Las cuentas, los perfiles, el
  centro, la unidad, el residente y los permisos los resuelve siempre SQL. El proveedor no recibe roles, ámbitos ni datos clínicos.
- `dbo.cuentas.sujeto_externo` es único y no se puede modificar (trigger de `0023`). Administración da de alta la cuenta (ADM-13) antes del
  primer acceso.
- Dos poblaciones: profesionales en tablets de planta compartidas y familiares en su móvil. PWA sin modo offline. Plataforma necesita
  autenticación reforzada (ADR 0006).
- Datos de salud bajo el RGPD, preferencia por tratarlos en la UE, un solo desarrollador sin equipo de operación, y un piloto de 100 a
  2.500 usuarios activos al mes.
- Se conservan los requisitos del ADR legado (`legado-cloudflare-final:docs/legado-cloudflare/docs/architecture/0005-seleccion-proveedor-autenticacion.md`,
  apartado 3), entre ellos: TOTP y passkeys evaluables, y el correo o el SMS no se consideran equivalentes a un factor resistente al phishing.

## Lo que cambió al revisarlo (2026-10-21, fuentes oficiales)

- **Microsoft Entra External ID** (tenant externo):
  - sigue **sin TOTP**: los segundos factores son código por correo, SMS (de pago) y passkey
    ([MFA en tenants externos](https://learn.microsoft.com/en-us/entra/external-id/customers/concept-multifactor-authentication-customers),
    actualizado el 2026-06-17);
  - las passkeys exigen un **dominio propio servido por Azure Front Door** (unos 35 $ al mes), y Front Door está **excluido del EU Data
    Boundary** ([servicios excluidos](https://learn.microsoft.com/en-us/privacy/eudb/eu-data-boundary-excluded-services)). Además, la
    pantalla para registrarlas la construye la aplicación con permisos altos de Graph, y Conditional Access **no puede exigirlas** (no hay
    *authentication strengths* en tenants externos)
    ([passkeys](https://learn.microsoft.com/en-us/entra/external-id/customers/how-to-sign-in-with-passkey), 2026-10-06);
  - **no hay invitaciones para usuarios**: la aplicación crea la cuenta con Graph y una contraseña temporal que alguien tiene que entregar
    ([funcionalidades de los tenants externos](https://learn.microsoft.com/en-us/entra/external-id/customers/concept-supported-features-customers));
  - ninguna página oficial confirma que el EU Data Boundary cubra los tenants externos
    ([residencia de datos en la UE](https://learn.microsoft.com/en-us/entra/fundamentals/data-storage-eu) habla de Entra ID en general);
  - todo el mundo necesitaría correo para entrar y para el código.
- **Auth0 con tenant en la UE:** el TOTP pide el plan Essentials (unos 175 $ al mes con 2.500 usuarios; el reparto de factores por plan
  solo lo confirma un foro) y la revocación de sesiones es solo de Enterprise ([precios](https://auth0.com/pricing)).
- **ASP.NET Core Identity (.NET 10)** trae de serie TOTP, códigos de recuperación, bloqueo por intentos y passkeys (en MVC, las passkeys se
  montan a mano y cuentan como primer factor)
  ([passkeys en ASP.NET Core Identity](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/passkeys), 2026-10-13).
- La pulsera NFC con PIN del ADR 0009 obliga, con cualquier proveedor, a que ResidApp custodie los PIN y verifique la pulsera.

## Decisión

**ASP.NET Core Identity propio, sobre nuestra Azure SQL.**

- TOTP, códigos de recuperación, bloqueo por intentos y passkeys sin coste ni tercero nuevo; los datos de identidad quedan en la misma base
  (UE) que el resto.
- Alta por **invitación de un solo uso** que entrega Administración (enlace o QR), sin depender de que cada auxiliar tenga correo.
  Recuperación por Administración, que no rebaja el segundo factor.
- Sesiones revocables en SQL, que ya existen (incremento I0).
- **A cambio**, ResidApp custodia las credenciales: hashes de contraseña (los de Identity), secretos TOTP y claves de passkeys. Exige
  configurar bien el bloqueo, el límite de intentos y los registros de seguridad (hallazgo A4), y está entre lo que revisará el DPO.
- `sujeto_externo` sigue siendo la clave de la identidad. **Decidido en I1:** el usuario de Identity es la cuenta (`Id = cuentas.id`,
  `UserName = sujeto_externo`); Identity solo aporta `UserManager` (contraseña, bloqueo, TOTP, códigos de recuperación) sobre
  `dbo.credenciales`, sin `SignInManager` ni su cookie: la sesión es la de I0.

## Incrementos

| Incremento | Entrega | Estado |
| --- | --- | --- |
| **I0** | **Capa común, independiente del proveedor**: sesión con cookie cifrada por Data Protection y validada contra `dbo.sesiones` (script `0061`) en cada petición, con inactividad (30 min) y caducidad absoluta (12 h) que fallan cerradas; cierre de sesión que la invalida en el servidor; política global que exige sesión salvo en las pantallas públicas; acceso de desarrollo solo si se habilita y, fuera de Development, con una clave que no está en el repositorio; límite de intentos; HTTPS obligatorio, HSTS y cookies `Secure`. | Hecho el 2026-10-21; el acceso de desarrollo se retiró el 2026-10-24 |
| **I1** | **ASP.NET Core Identity** (script `0062`): `/Acceso/Entrar` con contraseña (12 caracteres o más, sin reglas de composición); TOTP obligatorio para el personal y Plataforma, con alta en el primer acceso (QR) y 10 códigos de recuperación de un solo uso guardados como resúmenes SHA-256; familiares solo con contraseña hasta que CJ responda la 3.2; bloqueo tras 5 fallos (contraseña o código) durante 15 minutos, contados en SQL; mismo mensaje para todo fallo; límite de intentos por IP; registro de accesos `dbo.eventos_acceso`, inmutable y separado de la auditoría clínica, más avisos en el registro técnico. El acceso de desarrollo sigue (con clave en Azure dev) hasta I2 y pone la contraseña de prueba (`DevAuth/Credenciales`). | Hecho el 2026-10-22 |
| **I2** | **Invitaciones de un solo uso** (script `0063`): Administración entrega desde la ficha de la cuenta o la autorización del familiar una hoja con QR y enlace (`/Acceso/Invitacion/{token}`), y Plataforma, la de una cuenta de Administración; solo se guarda el resumen SHA-256 del token, vale 72 horas, una nueva anula la anterior y se usa una vez. Con ella la persona elige su contraseña y, si es del personal, activa el TOTP, **que ya solo se da de alta desde una invitación**. Si la cuenta ya tenía contraseña es de **recuperación**: sustituye contraseña y segundo factor y cierra todas sus sesiones (motivo `RECUPERACION`). Las mismas reglas que suspender: no la propia cuenta ni cuentas con perfiles en otros centros. Auditoría administrativa y registro de accesos. Las cuentas de demostración reciben su invitación desde la app (sin secretos en los seeds); `DevAuth/Credenciales` crea una para la cuenta de la sesión. El acceso de desarrollo se mantiene en Azure dev hasta los datos reales (decisión de Orlando). **Ajuste del límite por IP (2026-10-22):** el límite de 10 peticiones por minuto contaba también los accesos correctos y bloqueaba a una residencia entera detrás de una sola IP (5 personas entrando a la vez); ahora hay un techo de 120 por minuto (`Acceso:IntentosPorMinuto`, contra inundaciones) y un contador de fallos por IP (`AccessFailureThrottle`, `Acceso:FallosPorIp` = 20 en 15 minutos, contra el *password spraying*, que el bloqueo por cuenta no ve; los accesos correctos no cuentan). El contador vive en memoria: se reinicia con cada despliegue y con varias instancias se multiplica. | Hecho el 2026-10-22 |
| **I2b** | **Vincular cuentas que ya existen en otro centro** (script `0065`; ADR legado 0005: «reunir dos identidades exige verificación y procedimiento explícitos», sin vincular por nombre ni correo): la Administración del centro que da el acceso emite una **hoja** (perfil de personal y unidades de su ámbito, **sin decir a qué cuenta**: no puede descubrir qué cuentas existen), con el resumen SHA-256 del token, 72 horas y un solo uso; la persona la **canjea desde «Mi cuenta»** ya con contraseña y segundo factor (solo cuentas activas con TOTP, que es lo que la verifica; no la de quien emitió), lo que no concede nada; y la Administración **confirma o rechaza** viendo quién canjeó, momento en que se crea el ámbito de perfil y sus unidades (el mismo INSERT y las mismas comprobaciones de «Conceder perfil»). Una hoja sin canjear se anula. Auditoría administrativa `ACCOUNT_LINK_ISSUE/CANCEL/CONFIRM/REJECT` y registro de accesos `VINCULACION_ACEPTADA`. **Reglas de una cuenta en varios centros (decididas por Orlando el 2026-10-23, pendientes de la revisión del DPO):** ninguna Administración la suspende, le cambia el nombre ni le entrega invitaciones (`ACCOUNT_OTHER_CENTERS`); lo hace **Plataforma** desde «Cuentas de varios centros» (invitación de recuperación, suspender y reactivar, que valen para todos sus centros y se anotan en la auditoría de cada uno); cada Administración solo revoca su propio perfil, y eso no suspende la cuenta. Solo perfiles de personal: los familiares quedan fuera (su acceso va ligado a un residente de un centro). | Hecho el 2026-10-23 |
| **I3** | **«Mi cuenta»** (ADM-30 y FAM-16; script `0064`, `/Cuenta` en el menú de usuario, para todos los perfiles): cambiar la propia contraseña (pide la actual; cierra las demás sesiones de la cuenta; una actual incorrecta cuenta para el bloqueo y para el límite por IP), generar 10 códigos de recuperación nuevos (pide contraseña y código TOTP vigente; los anteriores dejan de valer) y ver y cerrar las propias sesiones abiertas (solo las de la cuenta, con la IP de su entrada), más los últimos 10 eventos de acceso de la cuenta. **No** da de alta, quita ni cambia el TOTP (solo desde una invitación, decisión de Orlando) ni edita los datos propios del familiar de FAM-16. Registro de accesos: `CONTRASENA_CAMBIADA`, `CODIGOS_REGENERADOS`, `SESION_CERRADA`; motivo de cierre `CIERRE_PROPIO`. | Hecho el 2026-10-22 |
| **I4** | **Passkeys** (WebAuthn; script `0066`): entrada completa **sin contraseña ni código del móvil**, con verificación de usuario obligatoria (huella, cara o PIN) y passkey «descubrible» (no se escribe el usuario). Se registran desde «Mi cuenta» pidiendo contraseña y TOTP vigente, hasta 10 por cuenta, y se quitan allí; solo personal con TOTP (los familiares quedan fuera hasta la 3.2 de CJ). **Plataforma entra solo con passkey** en cuanto tiene una (la contraseña con código se cierra para esa cuenta) y no puede quitar la última; sin ninguna, su primer acceso con contraseña y código la lleva a «Mi cuenta» a crear la primera (no se bloquea el resto de la aplicación). La invitación de recuperación **borra las passkeys** de la cuenta. Sin `SignInManager`: `PasskeyHandler<CredentialAccount>` a pelo y el estado de cada ceremonia en `PasskeyStateCookie` (cifrada por Data Protection, 5 minutos, un solo uso; el alta, ligada a la sesión que la pidió, y se comprueba que la attestation es de esa cuenta). Origen válido: HTTPS y `Acceso:PasskeyDominio` o sus subdominios (`http://localhost` solo en Development); **sin ese ajuste las passkeys están desactivadas**. Una cuenta bloqueada por intentos tampoco entra con passkey (como en Identity). Registro de accesos: `ENTRADA_PASSKEY`, `PASSKEY_ALTA`, `PASSKEY_BAJA`, `PASSKEY_FALLIDA`. No se guarda la atestación del fabricante ni se verifica (atestación `none`). | Hecho el 2026-10-23 |
| **Retirada** | **Fuera el acceso de desarrollo** (script `0067`, sin `DevAuth`): en todos los entornos solo se entra con contraseña y código del móvil o con passkey. La primera credencial de Plataforma la emite quien administra la base con `database/operaciones/invitar_cuenta.sql` (emisor `ARRANQUE`); las cuentas de prueba (`database/seed/centros_prueba.sql`, dos juegos: CJ y Orlando) se dan de alta con su invitación, y las pruebas funcionales entran por `EntradaDePruebas`, que solo existe en su servidor de pruebas. | Hecho el 2026-10-24 |
| I5 | Pulsera NFC con PIN (ADR 0009) como entrada rápida en tablet compartida. **Diseño decidido el 2026-11-20 (Orlando, tras la lectura de `dpo-residapp`):** solo perfil Auxiliar y ligada al ámbito de su centro; voluntaria y apagada por defecto en cada centro; pulsera NTAG 424 DNA (se descarta la llave FIDO2); PIN de 6 cifras con secreto aparte y bloqueo a los cinco fallos; sesión de alcance reducido con lista blanca; y **solo en tablets compartidas registradas (D0 a D2 del ADR 0016), aunque el centro no tenga restricción general de aparatos**. Guías: `docs/seguridad/pulsera-nfc-guia-implementacion.md`, `docs/seguridad/pulsera-nfc-guia-administracion.md` y `docs/seguridad/pulsera-nfc-especificacion-compra.md`; lectura del DPO: `docs/privacidad/pulsera-nfc-pin-lectura-dpo.md`. | Pendiente (nada construido) |

**I4 en lenguaje llano.** Una *passkey* («llave de acceso») es una credencial guardada en el móvil o el portátil de la persona que se
desbloquea con la huella, la cara o el PIN: hace de contraseña y de código a la vez, y solo vale en la web de ResidApp, así que una web falsa
no puede usarla. *WebAuthn* es el estándar de los navegadores que lo hace posible. ResidApp guarda solo la clave que comprueba la credencial, no
la que la desbloquea, que no sale del dispositivo. Una *cookie* es un pequeño fichero que el navegador conserva un rato: aquí guarda, cifrada, el
punto en que va un registro o una entrada, para que nadie lo altere. El *dominio* es el nombre de la web (por ejemplo,
`app-residapp-dev.azurewebsites.net`). La *atestación* es la prueba que da el fabricante del dispositivo sobre sí mismo; ResidApp no la
pide. `SignInManager` es la pieza de Identity que gestiona las entradas; aquí no se usa, y por eso el estado lo guarda nuestra cookie.

Criterios de aceptación: los casos AUTH-SPIKE-T02 a T06 del spike legado contra el almacenamiento real. Desde I0 los cubre
`tests/FunctionalTests/SesionTests.cs`: la identidad entra solo por el puerto (una cookie fabricada no da acceso); una sesión cerrada se
deniega en la petición siguiente; la renovación no amplía la caducidad absoluta; la inactividad y la caducidad fallan cerradas; y una cuenta
suspendida se deniega aunque la sesión sea válida.

Desde I1 los cubren además `tests/FunctionalTests/AccesoTests.cs` y `tests/IntegrationTests/SqlCredentialStoreTests.cs`; desde I2,
`tests/FunctionalTests/AccesoTests.Invitaciones.cs` y `tests/IntegrationTests/InvitacionesAccesoTests.cs`; desde I3, `tests/FunctionalTests/AccesoTests.Cuenta.cs` y `SqlSessionStoreTests`; desde I4, `tests/FunctionalTests/AccesoTests.Passkeys.cs` (con
`SoftwareAuthenticator`, un autenticador ES256 de pruebas) y las de passkeys de `SqlCredentialStoreTests`.

**Cómo se anotan los cierres de sesión (script `0144`, 2026-12-23; lectura de `dpo-residapp` ese día).** `dbo.sesiones` es el registro de cuándo y por qué terminó
cada sesión: cada fila acaba con una hora (`cerrada_en`) y un motivo (`motivo_cierre`), y la hora es la del hecho, no la de quien lo anota.

- **Acciones** (`LOGOUT`, `CIERRE_PROPIO`, `CAMBIO_IDENTIDAD`, `RECUPERACION`, `CAMBIO_CORREO`, `SUSPENSION`): llevan la hora de la acción. Si una acción cierra
  varias sesiones a la vez, las que ya habían dejado de valer conservan su motivo y su hora reales; la acción solo cierra con el suyo las que seguían vivas.
- **Fin de uso o de vigencia** (`INACTIVIDAD`, `CADUCIDAD`): no es la acción de nadie, la sesión deja de valer. La hora anotada es la última actividad más la
  inactividad permitida (30 minutos) o la caducidad absoluta de la fila (12 horas desde que se abrió), la que llegue antes; el motivo es `CADUCIDAD` si empata o gana
  la caducidad. La actividad se guarda como mucho una vez por minuto, así que la hora es aproximada al minuto. La anota la propia aplicación si una petición llega
  con la sesión ya terminada (en la práctica, la caducidad absoluta: la cookie caduca a la vez que la inactividad) y, si nadie vuelve, una tarea cada 10 minutos
  (`dbo.cerrar_sesiones_terminadas`, solo `residapp_tareas`), con un margen de 5 minutos para no adelantarse a la aplicación. La regla es una sola
  (`SessionPolicy.EndOf`) y una prueba comprueba que la aplicación, la tarea y los cierres de varias dan el mismo resultado.
- **Suspender una cuenta** (Administración o Plataforma, y la anonimización de un familiar cuando suspende su cuenta) cierra en la misma transacción todas sus
  sesiones abiertas, con `SUSPENSION` las que seguían vivas; reactivarla no las devuelve y cierra las que quedaran abiertas.
- **Lo que no se escribe:** ni evento de acceso ni fila de auditoría por cada cierre, porque no actúa ninguna persona (ADR 0012) o ya consta la suspensión o la
  reactivación. El latido de la tarea no lleva el número de cierres.
- **Finalidad:** la de seguridad. La hora de fin no es un registro de jornada. [Pendiente: el centro y su delegado confirman esta limitación de uso.]
- **Límite conocido:** la tarea usa una sola inactividad (`Sesion:InactividadMinutos`). El día que haya sesiones con inactividad distinta (pulsera NFC, I5), la
  inactividad tendrá que guardarse en cada sesión al abrirla.

**Lo que I1 e I2 dejan conscientemente para después (revisar con el DPO):**

- La clave TOTP se guarda en claro en `dbo.credenciales`, como en el almacén por defecto de Identity: quien lea la base puede calcular
  códigos. Cifrarla con Data Protection obligaría a no perder nunca sus claves.
- ~~Quien conozca la contraseña de una cuenta del personal sin TOTP puede dar de alta su propio segundo factor.~~ Cerrado en I2: el
  segundo factor solo se da de alta desde una invitación.
- Quien tenga la hoja de una invitación sin usar entra en esa cuenta: es el secreto que se entrega en mano, por eso vale 72 horas, una
  vez, y se puede anular. Una recuperación no cambia nada hasta que se usa (si hay sospecha, se suspende la cuenta). Suspender cierra además las
  sesiones abiertas (`0144`); reactivar no las devuelve.
- Un mismo código TOTP vale durante su ventana (unos 90 segundos a cada lado); Identity no impide reutilizarlo.
- `eventos_acceso` guarda la IP del intento: el plazo de conservación lo decide el DPO.
- Las cuentas de Plataforma no se recuperan desde la app: por SQL, como su alta (ADR 0006). Desde I4, si una pierde todas sus passkeys, se
  borran sus filas de `dbo.passkeys` y vuelve a entrar con contraseña y código del móvil, que la llevan a «Mi cuenta» a registrar otra.

## Puertas abiertas

1. **DPO de la residencia piloto:** EIPD; qué datos de identidad se guardan y cuánto tiempo; aceptación del segundo factor por población.
2. **Segundo factor por población** (lo propone Seguridad y lo valida el DPO): TOTP o passkey para el personal; para familiares, código por
   correo (CJ, pregunta 3.2 de `docs/pendientes-cj/portal-familiar-confirmaciones-cj.html`; Orlando, 2026-11-26: sin correo no hay portal;
   construido el 2026-11-26 y apagado por defecto, ver ADR 0012); passkey obligatoria para Plataforma.
3. **Tablets compartidas:** tiempo de inactividad definitivo y entrada rápida (I5).
4. **Contradicciones (I2 no las necesita: la invitación se entrega en mano, sin correo):** el correo de los familiares es opcional en el alta; FAM-10 dice «sin correo ni SMS en el
   piloto». La auditoría de autenticación separada de la clínica que pide el ADR legado existe desde I1 (`dbo.eventos_acceso`;
   antes solo había entradas y salidas en `dbo.sesiones`).

5. **Dominio de las passkeys (I4; decidido el 2026-10-23; revisado el 2026-10-30):** una passkey queda ligada al dominio donde se registró y no
   se mueve a otro. `ServerDomain` (`IdentityPasskeyOptions`) irá **explícito por entorno** en la configuración (`Acceso__PasskeyDominio`), nunca
   deducido de la cabecera `Host`, y será **el subdominio exacto de la aplicación de cada entorno**, no el dominio base: `dev.residapp.es` en
   desarrollo y `app.residapp.es` en producción. Las webs comerciales (`residapp.es`, `residapp.cat`) y el remitente de avisos
   (`avisos.residapp.es`) quedan fuera del alcance de las passkeys. Las passkeys de desarrollo no se migran a producción. Condiciones: (a) ninguna
   cookie de la aplicación llevará el atributo `Domain`; (b) HSTS no se activará con `includeSubDomains` ni `preload` en el dominio raíz; (c) el
   DNS de `app.` se crea solo cuando exista producción, y el de cada subdominio se borra antes de borrar el recurso de Azure al que apunta; (d) el
   registro `TXT` `asuid.<subdominio>` que Azure ofrece para demostrar la propiedad es obligatorio. Si el nombre de una aplicación cambiara
   después, cada persona tendría que registrar otra passkey. (Texto aprobado por Orlando el 2026-10-29,
   `docs/pendientes-cj/archivados/adr-0007-passkeys-por-entorno.html`.)

## Alternativas descartadas

| Opción | Por qué no |
| --- | --- |
| Microsoft Entra External ID | La propuesta anterior. Sin TOTP, passkeys caras y fuera del EU Data Boundary por Front Door, sin invitaciones y sin confirmación por escrito de la residencia UE de los tenants externos. Sería la opción si se prefiriera no custodiar credenciales y se aceptara el código por correo. |
| Auth0 con tenant en la UE | Coste (175–545 $ al mes para TOTP o WebAuthn), revocación de sesiones solo en Enterprise y otra cadena de subencargados fuera de Azure. |
| Keycloak, Duende IdentityServer | Otro servidor que operar u otra licencia. |
| Azure AD B2C | Ya no se vende a clientes nuevos. |
| WorkOS AuthKit, Clerk | Tratan la identidad en EE. UU. y encajan peor con .NET. |
