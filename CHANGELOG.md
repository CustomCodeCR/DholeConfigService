## [2.2.4] - 2026-12-29

- Resuelve aliases exactos de ciudades hacia puertos mediante un UN/LOCODE compartido.
- Consulta las ubicaciones operativas vigentes con una sola lectura de catálogo.

## [2.2.3] - 2026-12-29

- Parametriza el patrón de países del sincronizador geográfico y aísla sus fallos con reintentos acotados.
- Expone el estado de sincronización en el health de Config y valida la recuperación con PostgreSQL 16.

## [2.2.2] - 2026-12-29

- Centraliza ubicaciones internacionales de GeoNames y UN/LOCODE, conserva las referencias existentes y sincroniza PostgreSQL con respaldo en Redis.

## [2.2.1] - 2026-12-24

- Proyecta los proveedores activos de SRM categorizados como aerolíneas para Operaciones.

## [2.2.0] - 2026-12-20

- Catálogo de tipos de bultos bilingüe y búsqueda.

## [2.1.6] - 2026-12-15

- Align component and native build metadata with coordinated Dhole 7.9.5 recovery; preserve existing application behavior and require CI/staging before production promotion.

## [2.1.5] - 2026-12-14

- Repair legacy POD country metadata from unanimous active SD catalog evidence, preserving identities and explicit metadata. Restore the verified San Jose POD only if no historical entry exists and both original source identities agree. Clear POD cache after migration; add PostgreSQL regression tests.

## [2.1.4] - 2026-12-14

- Recover historical route references only against a unique active catalog identity with explicit country and terminal metadata, and report unresolved IDs without guessing. Preserve existing read scopes and legacy resolver contract.

## [2.1.3] - 2026-12-14

- Add functional worker readiness from real outbox and Redis consumer processing cycles and existing native health checks; publish a bounded local snapshot without exposing network ports. CI and staging pending.

## [2.1.2] - 2026-12-13

- Align HTTP/1 and HTTP/2 request header limits with the bounded 128 KiB granular JWT budget used by Gateway and Auth. Retain all existing authorization, realtime and request body limits. CI/staging pending.

## [2.1.1] - 2026-12-13 (reconciliation candidate)

- Reconcile master exact-image deployment, lease, protected production branch and SLO telemetry. Keep environment-specific staging, granular catalog and SRM permissions, crypto fixes and existing realtime. Retain master-only release provenance; CI and coordinated staging pending.

## [2.1.0] - 2026-12-12 (partial candidate; not deployable)

- Batch 34: require a dedicated Config route inventory machine capability, exact source and destination claims, and reject human sessions, impersonation, legacy and wildcard-only credentials. REST and realtime contracts unchanged; coordinated Gateway deployment required.

## [2.0.0] - 2026-12-12 (partial candidate; not deployable)

- Assign independent endpoint scopes for Operations destination profile resolution, route location resolution and transition rule reads. Keep explicit case-read and destination-country restrictions, bounded catalog reads, no-store and existing response contracts.

- Separate three cross-module SRM supplier discovery and coverage queries into individual read scopes; retain minimal projections and existing REST contracts without exposing administrative or bank data.

- Standardize ten supplier CRUD, bank-account view/replace, evaluation and contract policies as distinct Config-owned SRM endpoint scopes. Preserve finance encryption, no-store, dependency checks, archive semantics, and existing outbox contracts; no new privileges or endpoints.

- Separate supplier followup read/append and route read/create/edit/delete into six endpoint-specific scopes. Retain immutable followup history, route ownership checks, audit and outbox events; cross-module coverage routes unchanged.

- Separate SRM supplier-type discovery, legacy partner discovery/import and Hacienda lookup into four independently assignable scopes. Preserve catalog data, import idempotency and fiscal lookup contracts; team-derived Operations configuration routes remain pending.

- Add independent shared item-select and realtime owner-ACL scopes. Preserve lookup payloads and existing event contracts; Auth baseline and token renewal required before enforcement.

- Segregate 17 previously scoped catalog group and item REST actions; preserve routes and realtime event contracts. Shared authenticated item selects and realtime access remain unchanged pending coordinated default-access migration. Auth grants and Web checks must be integrated together; CI and staging required.

## [1.15.0] - 2026-12-10 (candidate)

- MINOR: catálogo marítimo RoRo y Break Bulk sin tamaño. Candidate synchronized with ConfigService 1.14.3 NU1903 security fix; full Pricing/Web/Operations integration and staging remain pending. Do not merge incomplete release.

## [1.14.3] - 2026-12-10 (candidate)

- PATCH: pin Microsoft.Bcl.Cryptography 10.0.16 in API, Infrastructure, Workers and IntegrationTests (GHSA-jhxf-6qff-p2jg), and Microsoft.AspNetCore.Mvc.Core 2.3.15 in IntegrationTests (GHSA-c35g-x539-955v). Preserve strict NuGet audit and warnings-as-errors. No API or realtime contract changes. CI/staging pending.

## [1.14.2] - 2026-12-09

- PATCH: reactivar categoría Transportista terrestre y devolver proveedores SRM activos con categoría terrestre aunque no tengan ruta exacta. Cobertura se informa sin inventarla; Pricing conserva filtro exacto, permisos y contratos existentes. CI/staging pendientes.

## [1.14.1] - 2026-12-09

- PATCH: consultar navieras activas desde PostgreSQL sin reutilizar snapshots Redis obsoletos y ampliar el límite del selector; conserva IDs, contratos REST y eventos existentes. Regresión de alta y baja de naviera. CI/staging pendientes.

## [1.14.0] - 2026-12-08

- Expose active SRM land-route supplier identities for Operations Origin using its existing read scope; reuse exact route coverage without granting Pricing or supplier administration permissions.

## [1.13.5] - 2026-12-01

- Production-only backport of hosted exact-image builds, host lease, dedicated runner and end-to-end SLO telemetry. Preserve the master business baseline and all existing production readiness checks. Pending coordinated validation.

## [1.13.4] - 2026-12-01

- Offload staging image builds to GitHub-hosted CI, verify exact commit artifacts and retain existing host lease and runtime validation. Candidate only; production unchanged.

## [1.13.3] - 2026-12-01

- Route staging and production to separate runner labels; guard host deployment with a worker-scoped shared lease; remove per-deploy image pruning. Preserve existing migrations, health checks and REST/realtime contracts.

## [1.13.2] - 2026-12-01

- Use persistent local base-image and BuildKit cache on automatic staging deployments; refresh upstream base images on manual runs. Bound infrastructure clone and pre-deployment image builds, preserve existing health and migration checks, and record end-to-end 300-second SLO including runner queue when available.

## [1.13.1] - 2026-11-30 (candidate)

- PATCH: POL, POE and POD allow identical display names for distinct CY, SD and APT terminals. Same-terminal duplicates remain rejected on create and update; non-route catalogs retain their policy.
- PostgreSQL trigger-maintained unique index (including catalogs created after migration) preserves active-name uniqueness per terminal only in route groups. Existing IDs, slugs, codes and history remain unchanged. Ambiguous name-only lookups return no match; explicit IDs, slugs and codes still resolve.
- REST, audit, cache invalidation and realtime event pipeline unchanged. Config 1.13.0 → 1.13.1; ecosystem candidate 1.152.13. CI and authenticated staging pending.

## [1.13.0] - 2026-11-28 (unpublished candidate)

- Add route identity and destination profile resolvers, inactive transition and country profile templates.
- QA, tag verification, staging and scope acceptance pending; production not authorized.

## [1.12.0] - 2026-11-18

### Added
- Editable Config catalog of CRM prospect acquisition sources: cold visits, referrals, social media, mapping by zone, calls, website, events and others.
- Idempotent non-destructive source migration preserving existing catalog references.

## [1.11.0] - 2026-11-18 (SRM · rutas de proveedores)

- MINOR DH-20261118-SRM-ROUTES-225: diez nuevas categorías de proveedores (sustitución no destructiva de Transporte), selección múltiple conservada.
- API CRUD con scopes de SRM, validación POL/POE/POD y modo, tablas PostgreSQL indexadas, auditoría por usuario y eventos en Outbox realtime; consulta mínima para Pricing.
- Config 1.10.1 → 1.11.0; Web 1.80.3 → 1.81.0; ecosistema 1.84.3 → 1.85.0. CI/staging pendientes; producción no autorizada.

## [1.10.1] - 2026-11-17 (SRM · reutilizar nombre archivado)

- PATCH DH-20261117-SRM-ARCHIVE-UI-203: crear un proveedor nuevo con el nombre de un proveedor previamente archivado ya no provoca srm duplicate-name; SRM valida solo nombres activos, mientras los otros catálogos mantienen la reserva histórica.
- Migración PostgreSQL parcial del índice único de nombre de CatalogItems (is_deleted = false). Los registros archivados conservan ID, slug, código, auditoría, referencias y datos históricos; los nuevos obtienen IDs/códigos/slugs nuevos. Rollback detecta duplicados antes de restaurar la restricción.
- Config 1.10.0 → 1.10.1; ecosistema 1.72.0 → 1.73.0. Requiere validación PostgreSQL y staging.

## [1.10.0] - 2026-11-17 (SRM · seguimiento y bitácora de proveedores)

- MINOR DH-20261117-SRM-RECORDS-201: bitácora append-only por proveedor con tipo de gestión, asunto, detalle, siguiente gestión opcional, autor y fecha de servidor.
- GET y POST /api/config/srm/suppliers/{supplierId}/followups; scopes SRM de lectura y edición, validación del proveedor, persistencia PostgreSQL, migración y evento Redis Outbox saneado.
- No se agregan documentos al catálogo JSON ni se altera la protección de cuentas bancarias. Config 1.9.1 → 1.10.0; ecosistema 1.70.1 → 1.71.4.

## [1.9.1] - 2026-11-17 (DH-20261117-CONFIG-APT-DEPLOY-191 · producción Config: build Docker resistente)

- PATCH: acota `apt-get update/install` en los dos Dockerfiles a 180/300 s, fuerza IPv4, limita tiempos de conexión y reintenta errores de red sin prompts de tzdata.
- Docker en staging y producción usa la red del host para el build, logs `--progress=plain` y tiempo máximo; los releases nuevos de producción cancelan el build anterior atascado con la misma concurrency key, sin tocar los contenedores existentes hasta construir ambas imágenes.
- API y workers conservan las mismas dependencias; no se cambian contratos REST, datos, OAuth, Redis, SignalR ni lógica de SRM.
- Config 1.9.0 → 1.9.1; ecosistema 1.70.0 → 1.70.1. Validar CI, staging y health tras despliegue.

## [1.9.0] - 2026-11-17 (SRM: eliminación lógica de proveedores)

- MINOR DH-20261117-SRM-SUPPLIER-DELETE-190: DELETE /api/config/srm/suppliers/{supplierId} protegido por srm.supplier.archive; verifica pertenencia a SRM y bloquea proveedores del sistema o con contratos/evaluaciones vinculados (409).
- Reutiliza DeleteCatalogItemCommand: eliminación lógica auditada, caché invalidada y eventos existentes mediante Outbox/SignalR; no borra datos bancarios cifrados ni referencias históricas.
- Config 1.8.1 → 1.9.0; ecosistema 1.69.1 → 1.70.0. CI/staging pendientes; sin autorización de producción.

## [1.8.1] - 2026-11-16 (SRM: IBAN seguro por país)

- PATCH DH-20261116-SRM-IBAN-181: endpoint bancario rechaza IBAN sin prefijo, longitud exacta o dígitos de control MOD-97 válidos según país registrado en Config; acepta números nacionales sin prefijo IBAN ficticio.
- Se conserva cifrado AES-256-GCM, scopes financieros, endpoint REST y evento de invalidación de realtime sin publicar datos bancarios. Pruebas de IBAN CR, DE, GB y de cuentas nacionales.
- Config 1.8.0 → 1.8.1; ecosistema 1.66.1 → 1.66.2; CI/staging pendientes y producción no autorizada.

## [1.8.0] - 2026-11-16
### Added
- Datos corporativos SRM y validación de contacto financiero, normalización UPPER CASE en API.
- Consulta de contribuyentes de Costa Rica mediante Hacienda con caché 12 horas y control de concurrencia.
- Almacenamiento bancario separado y cifrado AES-256-GCM con scopes específicos; cambios notifican por Outbox sin transmitir datos bancarios.
- Migración config.srm_supplier_bank_records. Requiere llave DHOLE_SRM_BANK_KEY_BASE64 de 32 bytes para habilitar lectura y guardado.
- Release DH-20261116-SRM-SUPPLIER-FINANCE-176 (ecosistema 1.64.0); CI, migración y staging pendientes.

## [1.7.0] - 2026-11-16 (Inventario protegido para API Manager)

- MINOR DH-20261116-API-ROUTES-DEFAULTS-165: publica GET /api/internal/third-party-route-catalog con métodos y rutas runtime, accesible solo con JWT y scope integrations.thirdparty.manage; no necesita Swagger de desarrollo.
- Oculta rutas internas, credenciales y sondas; no modifica seguridad de ninguna operación.

## [1.6.0] - 2026-11-14 (API Manager discovery)

- MINOR: catálogo interno seguro de rutas REST configurables para el administrador, sin publicar datos ni endpoints externos automáticamente.
- Release global Dhole 1.56.0; conserva API y catálogos Config.

# Changelog

## [1.5.0] - 2026-11-12

- MINOR DH-20261112-CRM-ACTIVITY-TYPES-125: incorpora al catálogo CRM Seguimiento comercial (COMMERCIAL_FOLLOWUP), WhatsApp, Recomendación y Oferta; se conserva CALL con nombre visible «Llamada telefónica» y el seguimiento FOLLOWUP independiente.
- Migración idempotente sin eliminar referencias existentes ni modificar REST, SignalR u Outbox.
- Fija Microsoft.AspNetCore.WebUtilities 2.3.14 (GHSA-6527-9fp8-r4x6) en Infrastructure para resolver la dependencia transitiva vulnerable y mantener activo el control NU1902. Config 1.4.1 → 1.5.0; ecosistema 1.46.0. CI y staging pendientes; producción no autorizada.

## [1.4.1] - 2026-11-09

- PATCH: transactional metadata-only config.catalog-list invalidations on all catalog-item and group mutations so newly created ports and dropdown options can refresh through NotificationsHub.
- Authenticated no-content owner ACL endpoint and staging DholeSystem/develop infrastructure. Ecosystem 1.15.2; production unchanged.


## [1.4.0] - 2026-11-09 (NotificationsHub universal realtime pilot; candidate)

- MINOR: retain existing domain Outbox/REST realtime producer under NotificationsHub-based universal delivery; no shared framework changes.
- Ecosystem candidate 1.14.0 / 16 Dhole repositories, release `rt-20261107-01` in isolated branch `feature/rt-notificationshub-20261109-01`.
- Staging deployment, operational audit and final integration remain pending. Production flags OFF.


## [1.3.6] - 2026-11-08 (Dhole realtime coordinated hardening)

- PATCH 1.13.15 ecosystem release alignment with F2/F6 AOF read-only checks and F10 branch-preservation fix. Service candidate unchanged; realtime flags OFF and gates F6–F10 not formally approved.



## [1.3.5] - 2026-11-08 (F9 review candidate)

- PATCH SemVer global 1.13.14 para excepción F3 en revisión de F9. Mantiene gates formales, flags OFF y prohibición de despliegue hasta verificar staging y durabilidad.



## [1.3.4] - 2026-11-08 (candidato F3)

- Sincronización PATCH de la versión global 1.13.13 correspondiente al ensayo WSS/Traefik de DholeApiGateway; sin nuevas modificaciones funcionales ni despliegue.



## [1.3.3] - 2026-11-08 (F6/F9 staging-audit candidate)

- Sincroniza Dhole Realtime `rt-20261107-01` a versión global `1.13.12` tras incorporar auditoría real de persistencia en staging. PATCH 1.3.2 → 1.3.3; no modifica rutas, eventos, datos, contratos REST ni flags. No se fusiona hasta completar gates formales.



## [1.3.2] - 2026-11-08 (candidato F9)

- Corrige el CI principal de integración MSTest: comparaciones de versiones convertidas a `Assert.IsGreaterThan` y elimina una aserción tautológica de la constante de stream; no cambia productores, eventos, contratos ni datos. Sincroniza la versión global candidata `1.13.11` con el próximo manifiesto de batch.



## [1.3.1] - 2026-11-08 (candidato F9, sin publicación)

- Sincroniza metadatos de versión global del batch Dhole Realtime `rt-20261107-01` a `1.13.10`; actualización PATCH independiente de DholeConfigService `1.3.0` → `1.3.1`. No cambia contratos REST, datos, lógica de negocio ni flags; requiere gates F0–F8 y CI de SHA final antes de merge.



## [1.3.0] - 2026-11-08 (candidato F6.05, no liberado)

- SRM: nuevo evento `srm.supplier.changed.v1` separado de `config.catalog-item`, accesible únicamente con `srm.supplier.read` y verificación de grupo real `srm-suppliers`; evita conceder ámbitos de administración Config a operadores SRM. Compilación y 4 pruebas CI PASS #42501309773.

- Config/SRM: invalidaciones mínimas para grupos/items de catálogo desde SaveChanges con el Outbox durable existente; cubre mutaciones directas de SRM persistidas en catálogo.
- Stream independiente `dhole.config.realtime.v1`, payload sin datos del proveedor/catálogo y flags de batch apagados. El consumidor deberá consultar REST autorizado, sin confiar en hints de versión de distintas instancias.
- Pruebas de esquema, flags, aislamiento y versiones locales; SemVer 1.2.1 → 1.3.0, versión global candidata 1.13.0. Sin deploy.


## [1.2.1] - 2026-11-05

- Despliegues push master/develop sin cancelaciones ni aprobaciones manuales.
- Metadatos nativos y validación SemVer actualizados para Dhole.


### Notas conservadas de master


- Actualiza versión SemVer del componente y metadatos del ecosistema Dhole 1.3.1.
- Garantiza despliegues por push en master/develop y preserva las comprobaciones CI.


## [1.2.0] - 2026-11-05

- Incorporates universal Dhole SemVer policy with GitHub Actions checks.
- Synchronizes service assembly metadata with the ecosystem version.
- Adds permanent Codex instructions and coordinated release requirements.
