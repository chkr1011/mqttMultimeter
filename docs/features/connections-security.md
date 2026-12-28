---
title: MQTT 5.0 Connections, TLS/mTLS & Enhanced Authentication
description: Connect over TCP or WebSocket with MQTT 5.0 SCRAM, Kerberos, OAuth2/JWT, mTLS certificate chains, broker TLS diagnostics, OS key store secrets, and JSON profile export.
ogImage: screenshots/conn-connack.png
---

# Connections, TLS & Authentication

Manage multiple broker profiles side by side. Each profile stores its own transport, MQTT version, TLS certificates, authentication settings, and message buffer limits.

<div class="rider-grid">
<div class="rider-card">
<div>

### Transports, sessions, and WebSockets

Connect over raw **TCP** (`Host` + `Port`) or **WebSocket** (`URI`), with support for MQTT **5.0.0**, **3.1.1**, and **3.1.0**.

WebSocket connections support custom subprotocols (e.g. `mqtt, mqttv3.1`) and custom HTTP headers. Individual header values can be marked as secret (stored in the OS key store and excluded from plaintext JSON and exports).

Under **Message Processing**, you can configure `Max UI items` (1,000 to 100,000) and `Drop messages on overload` per server so busy brokers never freeze the UI.

</div>

![Server and session connection options](/screenshots/conn-server-session.png)

</div>
<div class="rider-card">
<div>

### MQTT 5.0 Enhanced Auth, OAuth2/JWT, and OS key store

Besides standard username/password login, mqttMultimeter supports MQTT 5.0 Enhanced Authentication (`AUTH 0x19`) including live **Re-Authenticate Now**:

- **SCRAM-SHA-256**, **SCRAM-SHA-512**, and **SCRAM-SHA-1**
- **Kerberos GS2-KRB5** and **GSSAPI** (OS SSO ticket cache or explicit credentials)
- **OAUTHBEARER** (RFC 7628) and **JWT** with an in-memory OAuth2 token helper (`Client Credentials`, `Resource Owner Password`, or static JWT) and proactive re-auth before expiry
- **SASL PLAIN**, **SASL EXTERNAL (mTLS)**, and **Custom** static method/data

Secrets can be saved in the **OS key store** (Windows Credential Manager, macOS Keychain, or Linux Secret Service) or referenced dynamically via `${ENV_VAR}` syntax.

</div>

![Authentication, OS key store, and SCRAM-SHA-256](/screenshots/conn-auth-scram.png)

</div>
</div>

<div class="rider-wide">

### Modernized CONNACK response and JWT inspection

After connecting, the **Response** panel shows the broker's `CONNACK` details across three tabs:

- **Overview:** MQTT 5.0 broker capability badges (`Max QoS`, `Retain`, `Wildcard Subscriptions`, `Subscription IDs`, `Shared Subscriptions`), reason code/string, assigned client ID, and negotiated session limits.
- **Authentication:** Auth method, binary auth data inspector, and a read-only **JWT Claims Inspector** showing token expiry, `iss`, `sub`, `aud`, scopes, roles, and decoded claims without exposing raw signatures.
- **User Properties:** Read-only key-value properties returned by the broker.

![CONNACK response with broker capabilities](/screenshots/conn-connack.png)

</div>

## TLS, mTLS & Export

- **TLS versions & overrides:** Choose `TLS 1.0` through `TLS 1.3`, set an **SNI Override**, configure **ALPN protocols** (e.g. `x-amzn-mqtt-ca`), or pin a leaf certificate by **SHA-256 fingerprint**.
- **Interactive Broker TLS Diagnostics:** Click **Inspect Broker TLS** to connect over TLS and inspect the negotiated protocol, cipher suite, ALPN, validation status, full certificate chain, SANs, and expiry dates — with one-click **Pin Leaf Certificate**.
- **Multiple client & CA certificates:** Add multiple mTLS client certificates from **PKCS#12 (`.pfx`/`.p12`)**, **PEM files**, **Inline PEM**, or the **OS Certificate Store**, plus custom CA trust chains.
- **JSON Export / Import:** Export a single connection or all connections to JSON and import them on another machine. Passwords, private keys, tokens, and secret headers are stripped automatically on export.
