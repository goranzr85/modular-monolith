# Keycloak self-registration and roles in the realm export

Research for issue #15. Facts, limits and options only; the design is decided later.

Checked on 2026-12-22 by reading documentation, source code and this repository. Nothing was run, so the
behaviour below has not been observed on a live Keycloak.
**[Doc]** means documented, **[Source]** means read in the source of the version in use, **[Repo]** means read in
this repository, and **[Inferred]** means my conclusion from those.

## Summary

1. **Version.** Aspire.Hosting.Keycloak 13.4.6-preview starts `quay.io/keycloak/keycloak:26.6`, a moving tag that
   pointed to 26.6.4 when checked. The committed export was made with 26.3.5.
2. **Self-registration** is one realm field, `registrationAllowed: true`. Default roles come from the realm role
   `default-roles-eshop-realm`: put `eshop-public` client roles in its composites and every registered user gets them.
3. **The whole manual setup fits in the export**: client roles, redirect URIs, web origins and test users.
   Imported users do **not** get default roles automatically, so each needs `default-roles-eshop-realm` listed.
   Without it the token lacks the `account` audience that the API requires.
4. **Learning about a new user.** The access token already carries a stable user ID, email and name, so the API can
   act on the first request. Keycloak also emits a `REGISTER` event, but it has no built-in HTTP or RabbitMQ
   listener: that path needs a custom Java provider or polling of the Admin API.
5. **Existing realm.** Startup import skips a realm that already exists. Editing the JSON makes Aspire recreate the
   container, but the data volume survives, so the edit has no effect until the realm or volume is removed, or the
   change is applied another way.
6. **Side effect to plan for.** Default roles go to everybody, and current permissions have no ownership checks.
   For example, `customer:view` lists all customers.

## 1. Which Keycloak runs

- The package pins registry `quay.io`, image `keycloak/keycloak`, tag `26.6`. [Source]
  [KeycloakContainerImageTags.cs at the package's commit][aspire-tags]. The strings in the restored 13.4.6-preview.1.26319.6
  assembly match.
- The registry listed `26.6` and `26.6.4` with the same digest. [quay.io tag API][quay]. Git tags above 26.6.4
  exist, but no matching image appeared in that listing. A machine with an older cached `26.6` image may run an
  earlier patch. [Inferred]
- In run mode the arguments are `start-dev --import-realm`. [Source] [KeycloakResourceBuilderExtensions.cs][aspire-kc]
- The export says `keycloakVersion: 26.3.5`. [Repo] The importer runs representation migrations when that field is
  set. [Source] [RealmManager.java][realm-manager]

Keycloak source links below are pinned to tag 26.6.4.

## 2. Self-registration and default client roles

### Turning it on

- The admin console switch is *Realm settings > Login > User registration*; a *Register* link then appears on the
  login page. [Doc] [Server administration guide 26.6.4][admin]
- In the export this is `registrationAllowed`, currently `false`. [Repo] The importer reads that field.
  [Source] [DefaultExportImportManager.java][import-manager]
- The `registration` flow is already in the export and bound as `registrationFlow`, with reCAPTCHA and terms
  disabled. [Repo] No flow change is needed. [Inferred]
- The export has no user profile configuration [Repo], so the default applies [Inferred]. It requires email, first name and
  last name from the user. [Source] [keycloak-default-user-profile.json][profile] It has no address or phone.

Related fields:

| Field | Now | Effect |
|---|---|---|
| `registrationEmailAsUsername` | `false` | When true, the form uses the email as username. [Source] [RegistrationUserCreation.java][reg] |
| `verifyEmail` | `false` | Verification needs realm SMTP settings, and `smtpServer` is empty. [Repo], [Doc][admin] |
| `resetPasswordAllowed` | `false` | No "forgot password" link; also needs SMTP. |
| `bruteForceProtected` | `false` | No lockout after failed logins. |

### Sending a shopper straight to the form

- The standard way is the OIDC parameter `prompt=create`; the older `/registrations` endpoint is deprecated since
  26.1. [Doc] [Upgrade notes 26.1][up261] With registration disabled, `prompt=create` returns an error page.
  [Source] [AuthorizationEndpoint.java][authz]
- The client locks `keycloak-js` 26.2.4. [Repo] Its `register()` still calls the deprecated endpoint, while
  `login({ prompt: 'create' })` passes the parameter through. [Source] [keycloak.js 26.2.4][kjs]
  The deprecated endpoint still exists in 26.6.4. [Source] [OIDCLoginProtocolService.java][oidc-service]

### Default client roles

- Default roles are assigned when a user is created or imported through identity brokering. [Doc]
  [Default roles][admin]
- Registration creates the user with the realm default role and any default groups. [Source]
  [DeclarativeUserProfileProvider.java][dupp], [JpaUserProvider.java][jpa-user]
- In JSON, the place is the `default-roles-eshop-realm` entry under `roles.realm`, not the top-level `defaultRole`
  object: composites are read from `roles`. Clients are created before roles, and a composite that names a missing
  client role fails the import. [Source] [RepresentationToModel.java][rtm], [DefaultExportImportManager.java][import-manager]

```json
"roles": {
  "realm": [{
    "name": "default-roles-eshop-realm",
    "composite": true,
    "composites": {
      "realm": ["offline_access", "uma_authorization"],
      "client": {
        "account": ["view-profile", "manage-account"],
        "eshop-public": ["<shopper role>"]
      }
    }
  }],
  "client": {
    "eshop-public": [{ "name": "<shopper role>", "clientRole": true }]
  }
}
```

- Keep the `account` entries. The API sets `Audience = "account"` [Repo], and the *audience resolve* mapper adds a
  client to the audience only if the user has a role in it; it never adds the requesting client. [Doc]
  [Audience support][admin], [Source] [AudienceResolveProtocolMapper.java][aud]
- Because the default role is a composite, adding a role to it also reaches existing users who hold it, once they
  get a new token. The access token lives 300 seconds. [Inferred], [Repo]

Options for structuring shopper roles:

| Option | Notes |
|---|---|
| `module:action` roles directly in the default role | Smallest change. |
| One composite role such as `shopper`, containing the permissions, in the default role | One name to manage. See the note below. |
| Default group with role mappings | `defaultGroups` is supported by the importer; registration joins them. Imported users do not join automatically. |

If the composite is itself a client role on `eshop-public`, its own name should also appear in the token's role
list, and therefore as a permission claim in the API. A realm role would avoid that. [Inferred]

### Consequences in this repository

[Repo] unless marked:

- `GET /api/customers/id` requires only a signed-in user, so any self-registered shopper could read any customer
  whose ID they know. `GET /api/customers` returns all customers to anyone with `customer:view`.
- `POST /api/orders/create` takes `CustomerId` from the request body. Order changes, including cancel, check only
  `order:update`, not who owns the order.
- No application code reads the caller's user ID today.

## 3. Moving the manual setup into the export

### Roles

`roles.client.eshop-public` is an empty array today. The 16 names in `permissions.ts` match the constants in the four
modules' `Permissions.cs` files. [Repo] Each needs only `name` (and `clientRole: true` for consistency with exports);
the importer generates an ID if none is given. [Source] [RepresentationToModel.java][rtm]

### Redirect URIs and web origins

`eshop-public` currently allows only `https://localhost:7089`. [Repo] The additions the client README asks for:

```json
"redirectUris": ["https://localhost:7089/*", "http://localhost:4200/*"],
"webOrigins": ["https://localhost:7089", "http://localhost:4200"]
```

- A `*` wildcard is allowed only at the end of a redirect URI, and narrower patterns are safer. [Doc]
  [Basic settings][admin]
- These URIs also cover the client's `/silent-check-sso.html` and its `/login` logout target: with no
  `post.logout.redirect.uris` attribute, Keycloak falls back to the redirect URIs. [Source]
  [OIDCAdvancedConfigWrapper.java][oidc-wrapper], [Repo]

### Test users

```json
{
  "id": "<fixed UUID>",
  "username": "shopper",
  "enabled": true,
  "email": "shopper@example.test",
  "emailVerified": true,
  "firstName": "Test",
  "lastName": "Shopper",
  "credentials": [{ "type": "password", "value": "<dev password>" }],
  "realmRoles": ["default-roles-eshop-realm"],
  "clientRoles": { "eshop-public": ["<extra operator roles>"] }
}
```

From [DefaultExportImportManager.java][import-manager] and [RepresentationToModel.java][rtm] [Source]:

- Imported users are created with default roles and default required actions **off**. Only listed roles are granted.
- `enabled` must be `true`; a missing value means disabled.
- A plain `value` is hashed on import. Pre-hashed `secretData` and `credentialData` are accepted too.
- `id` is kept, which gives a predictable `sub` for tests. [Inferred]
- A misspelled role in `realmRoles` or `clientRoles` is silently **created**, not rejected.
- Omitting the name or email probably triggers the *Verify Profile* action at first login, because it is enabled in
  the export and the default profile requires those fields. [Inferred]

### Passwords and secrets

- Startup import replaces `${ENV_VAR}` with container environment variables. [Doc] [Importing and exporting realms][ie]
  `${NAME:default}` also works, and an unknown name is left unchanged. [Source] [StringPropertyReplacer.java][spr]
  A password can therefore come from an Aspire parameter through `WithEnvironment` instead of being committed. [Inferred]
- The export holds no private keys or password hashes. It has one masked client secret, on `eshop-confidential`
  (line 760). [Repo]
- Admin console exports mask secrets with `*` and cannot include users. [Doc] [Import guide][ie] On import, a given secret is
  stored as is, so that client's real secret becomes the literal mask, which anyone can read in the repository.
  Removing the field makes Keycloak generate one. [Source] [RepresentationToModel.java][rtm], [Inferred]
  Nothing else in the repository refers to `eshop-confidential`.

### Keeping the file maintainable

- The docs say admin console exports are not suitable for transfer between servers; only CLI exports are, and the
  CLI export needs the server stopped. [Doc] [Import guide][ie] The committed file has the marks of a console export: a masked
  secret and only a service account user. [Inferred]
- Re-exporting from the console would therefore drop hand-written test users and any placeholders. Options are to
  edit the JSON by hand, or to use the CLI export and review the diff for hashes and keys. [Inferred]
- The docs require the name `<realm>-realm.json`, which here would be `eshop-realm-realm.json`. The current name
  works anyway, because startup import reads any other `.json` file as a single-file import. [Doc] [Import guide][ie],
  [Source] [ExportImportManager.java][eim] Separate `eshop-realm-users-0.json` files work only with the documented name.

## 4. How the API can learn about a new user

### Option A: token claims at first request

- `sub` comes from the default `basic` scope. [Doc] [Protocol mappers][admin] `email`, `email_verified`,
  `given_name`, `family_name` and `preferred_username` are mapped into the access token by the scopes `eshop-public`
  uses by default. [Repo]
- ASP.NET Core renames inbound claims by default, so `sub` arrives as `ClaimTypes.NameIdentifier` and `email` as
  `ClaimTypes.Email`. The host does not change this. [Source] [JwtBearerOptions.cs][jwt], [ClaimTypeMapping.cs][ctm], [Repo]
- Limits:
  - The API knows nothing about a user who registers but never calls it.
  - Two parallel first requests can race, so creation has to be idempotent, for example a unique key on `sub`. [Inferred]
  - Name and email are a snapshot. Later changes arrive only in later tokens.
  - `email_verified` is false after self-registration while verification is off, so email is not proof of identity. [Inferred]
  - The token has no address, but `Customer.Create` requires one, and `Customer` generates its own ID with no field
    for the Keycloak user. [Repo] A customer cannot be fully created from claims alone.

Variants: create a record in middleware or on demand in a handler, or have the client call an explicit
"complete my profile" endpoint at checkout, where the address is collected anyway.

### Option B: Keycloak events

- `REGISTER` is a user event. [Doc] [Event types][admin] It carries username, email, first and last name, and the
  user ID. [Source] [RegistrationUserCreation.java][reg]
- The two documented listeners are logging and email. [Doc] [Event listener][admin] The other factory I found in the
  source tree feeds metrics. None calls a URL or publishes to a broker. The step types in the Workflows feature don't
  either. [Source]

| Route | What it takes | Limits |
|---|---|---|
| Custom listener | Java JAR implementing the Event Listener SPI [Doc] [Development guide][dev], placed in `/opt/keycloak/providers` [Doc] [Containers guide][containers], and named in `eventsListeners` | Adds a Java build. It runs inside Keycloak's transaction, so the documentation advises sending after commit. A listener exception is logged and swallowed. [Source] [EventListenerProvider.java][elp], [EventBuilder.java][eb] |
| Poll `GET /admin/realms/{realm}/events?type=REGISTER` [Doc] [Admin REST API][rest] | `eventsEnabled: true` (now `false`) and a service account with `view-events` | Delay; the poller must track its position and remove duplicates. |
| Poll the Admin API user list | Service account with `view-users` | Same, and no event semantics. |

- There is no outbox: if the process stops between commit and send, a custom listener loses the message. [Inferred]
- `REGISTER` covers the registration form only. Imported test users raise none that I found in the import path, so
  they would be invisible to an event-only design. [Inferred]

A and B can be combined, but B alone still needs a fallback for missed events. [Inferred]

## 5. Import when the realm already exists

- "If a realm already exists in the server, the import operation is skipped." [Doc] [Import guide][ie] The match is by realm
  name, for the whole realm: nothing is merged. The log line is `Realm 'eshop-realm' already exists. Import skipped`.
  [Source] [ImportUtils.java][iu]
- `WithDataVolume()` mounts `/opt/keycloak/data`, which outlives the container. [Doc] [Aspire Keycloak integration][aspire-doc]
  `start-dev` uses the `dev-file` database by default, [Doc] [Database guide][db] stored there. [Inferred]
- In run mode `WithRealmImport` copies the file into the container; it is not a live mount. For a persistent
  container, changed file contents cause the container to be recreated. [Source]
  [ContainerResourceBuilderExtensions.cs][aspire-files]

So after pulling an updated export, a developer with an existing volume gets a new container, the old realm and no
error. A fresh clone or CI gets the new realm. [Inferred]

### Ways to apply a changed export

| Way | Effect | Cost |
|---|---|---|
| Delete the Keycloak container and volume, restart the AppHost | Clean import | Loses all Keycloak data, including registered users and the stored admin account. |
| Delete only the realm in the admin console, then restart Keycloak | Imported again, because the realm is missing [Inferred] | Loses realm users; keeps the `master` realm. |
| `kc.sh import --file ... ` (override is on by default) [Doc] [Import guide][ie] | Deletes and recreates the realm [Source] [ImportUtils.java][iu] | The server must be stopped. Aspire has no built-in step for it that I found. |
| Admin console partial import [Doc] [Import guide][ie] | Adds, skips or overwrites clients, roles, groups, identity providers and users | Does **not** apply realm settings such as `registrationAllowed`. [Source] [PartialImportManager.java][pim] Overwriting the default role deletes and recreates it; the effect on existing users was not checked. |
| Admin REST API or `kcadm` script | Changes an existing realm in place and keeps users | A second description of the realm to maintain beside the export. |
| Remove `WithDataVolume()` | The realm is imported whenever the container is recreated | Registered users vanish with the container. |

Every route that recreates the realm gives self-registered users a new `sub` when they register again, so rows in the
`eshop` database keyed by the old value become orphans. Fixed IDs avoid this for test users. New signing keys are also
generated, because the export has none, so old tokens stop working. [Inferred]

Separately, Aspire documents `WithRealmImport` as intended for local development and unsupported for
`aspire publish` and `aspire deploy`. [Doc] [Aspire Keycloak integration][aspire-doc]

## 6. Not confirmed

- Nothing was run: neither the JSON fragments nor the import of a 26.3.5 file into 26.6.4 was tested.
- Which 26.6 patch is cached on any developer's machine.
- What happens to existing users' role mappings when partial import overwrites the default role.
- Whether an import file from an earlier name stays in the volume after a rename. The import directory is inside the
  volume, so it may.
- `client/README.md` gives Keycloak as `http://localhost:8080`, while the client's environment files use `https`.
  Aspire switches the endpoint to HTTPS when a development certificate is configured [Source] [KeycloakResourceBuilderExtensions.cs][aspire-kc]; I did not
  check when that applies here.

## 7. Questions for the design tickets

1. Which permissions does a shopper get, and which endpoints need an ownership check before registration opens?
2. How is a Keycloak user linked to a `Customer`: `sub` as the key, or a separate column?
3. When is the customer record created, given that the address is known only at checkout?
4. Is email verification required? Mailpit is already planned and could receive Keycloak's mail as well.
5. How do developers with an existing volume receive export changes, and may local registered users be lost?
6. Where do test user passwords come from: committed development values or Aspire parameters?
7. Do end-to-end tests register a new user, use imported users, or both?

[aspire-tags]: https://github.com/microsoft/aspire/blob/87fe259e4fc244c599019a7b1304c85a1488f248/src/Aspire.Hosting.Keycloak/KeycloakContainerImageTags.cs
[aspire-kc]: https://github.com/microsoft/aspire/blob/87fe259e4fc244c599019a7b1304c85a1488f248/src/Aspire.Hosting.Keycloak/KeycloakResourceBuilderExtensions.cs
[aspire-files]: https://github.com/microsoft/aspire/blob/87fe259e4fc244c599019a7b1304c85a1488f248/src/Aspire.Hosting/ContainerResourceBuilderExtensions.cs#L1345-L1560
[aspire-doc]: https://aspire.dev/integrations/security/keycloak/
[quay]: https://quay.io/api/v1/repository/keycloak/keycloak/tag/?limit=100&onlyActiveTags=true&filter_tag_name=like:26.6
[admin]: https://www.keycloak.org/docs/26.6.4/server_admin/
[dev]: https://www.keycloak.org/docs/26.6.4/server_development/#_events
[rest]: https://www.keycloak.org/docs-api/26.6.4/rest-api/index.html
[ie]: https://github.com/keycloak/keycloak/blob/26.6.4/docs/guides/server/importExport.adoc
[containers]: https://github.com/keycloak/keycloak/blob/26.6.4/docs/guides/server/containers.adoc
[db]: https://github.com/keycloak/keycloak/blob/26.6.4/docs/guides/server/db.adoc
[up261]: https://github.com/keycloak/keycloak/blob/26.6.4/docs/documentation/upgrading/topics/changes/changes-26_1_0.adoc
[realm-manager]: https://github.com/keycloak/keycloak/blob/26.6.4/services/src/main/java/org/keycloak/services/managers/RealmManager.java#L578-L722
[import-manager]: https://github.com/keycloak/keycloak/blob/26.6.4/model/storage-private/src/main/java/org/keycloak/storage/datastore/DefaultExportImportManager.java#L979-L1030
[rtm]: https://github.com/keycloak/keycloak/blob/26.6.4/server-spi-private/src/main/java/org/keycloak/models/utils/RepresentationToModel.java#L153-L198
[profile]: https://github.com/keycloak/keycloak/blob/26.6.4/services/src/main/resources/org/keycloak/userprofile/config/keycloak-default-user-profile.json
[reg]: https://github.com/keycloak/keycloak/blob/26.6.4/services/src/main/java/org/keycloak/authentication/forms/RegistrationUserCreation.java
[authz]: https://github.com/keycloak/keycloak/blob/26.6.4/services/src/main/java/org/keycloak/protocol/oidc/endpoints/AuthorizationEndpoint.java#L222-L229
[oidc-service]: https://github.com/keycloak/keycloak/blob/26.6.4/services/src/main/java/org/keycloak/protocol/oidc/OIDCLoginProtocolService.java#L156-L163
[oidc-wrapper]: https://github.com/keycloak/keycloak/blob/26.6.4/services/src/main/java/org/keycloak/protocol/oidc/OIDCAdvancedConfigWrapper.java#L481-L510
[kjs]: https://github.com/keycloak/keycloak-js/blob/26.2.4/lib/keycloak.js
[dupp]: https://github.com/keycloak/keycloak/blob/26.6.4/services/src/main/java/org/keycloak/userprofile/DeclarativeUserProfileProvider.java#L162
[jpa-user]: https://github.com/keycloak/keycloak/blob/26.6.4/model/jpa/src/main/java/org/keycloak/models/jpa/JpaUserProvider.java#L110-L149
[aud]: https://github.com/keycloak/keycloak/blob/26.6.4/services/src/main/java/org/keycloak/protocol/oidc/mappers/AudienceResolveProtocolMapper.java#L142-L156
[spr]: https://github.com/keycloak/keycloak/blob/26.6.4/common/src/main/java/org/keycloak/common/util/StringPropertyReplacer.java
[eim]: https://github.com/keycloak/keycloak/blob/26.6.4/services/src/main/java/org/keycloak/exportimport/ExportImportManager.java
[iu]: https://github.com/keycloak/keycloak/blob/26.6.4/model/storage-services/src/main/java/org/keycloak/exportimport/util/ImportUtils.java
[pim]: https://github.com/keycloak/keycloak/blob/26.6.4/services/src/main/java/org/keycloak/partialimport/PartialImportManager.java
[elp]: https://github.com/keycloak/keycloak/blob/26.6.4/server-spi-private/src/main/java/org/keycloak/events/EventListenerProvider.java
[eb]: https://github.com/keycloak/keycloak/blob/26.6.4/server-spi-private/src/main/java/org/keycloak/events/EventBuilder.java#L261-L277
[jwt]: https://github.com/dotnet/aspnetcore/blob/v10.0.0/src/Security/Authentication/JwtBearer/src/JwtBearerOptions.cs
[ctm]: https://github.com/AzureAD/azure-activedirectory-identitymodel-extensions-for-dotnet/blob/dev/src/Microsoft.IdentityModel.JsonWebTokens/ClaimTypeMapping.cs
