---
title: Testing MQTT 5.0 Enhanced Auth (SCRAM, Kerberos, OAuth2/JWT) & mTLS
description: Configure and debug MQTT 5.0 Enhanced Authentication, OAuth2/JWT token refresh, mTLS certificate chains, broker TLS diagnostics, and OS key store secrets.
ogImage: screenshots/conn-auth-scram.png
---

# Testing MQTT 5.0 Enhanced Auth & mTLS

Enterprise MQTT 5.0 brokers often require SCRAM challenge-response, Kerberos SSO, short-lived OAuth2/JWT tokens, or mutual TLS with custom CA chains. mqttMultimeter lets you test and inspect all of them without writing a throwaway test client.

## 1. Inspect the broker's TLS chain first

Before troubleshooting mTLS handshake failures, open **Connect → TLS & CERTIFICATES** and click **Inspect Broker TLS**.

The diagnostic panel connects over TLS and shows:

- Validation status, negotiated TLS version, cipher suite, effective SNI, and ALPN
- The full certificate chain with subject, issuer, SANs, expiry badges, and SHA-256 fingerprints
- A one-click **Pin Leaf Certificate** button if you want strict fingerprint pinning

If your broker uses a private CA or requires client certificates, add one or more custom CA files/PEM chains and mTLS client certificates (`PKCS#12`, `PEM` files, `Inline PEM`, or the OS Certificate Store).

## 2. Configure MQTT 5.0 Enhanced Authentication

Switch **MQTT protocol version** to `5.0.0`, expand **AUTHENTICATION**, and pick your method:

- **SCRAM-SHA-256 / SCRAM-SHA-512 / SCRAM-SHA-1**
- **Kerberos GS2-KRB5 / GSSAPI** (uses your OS SSO ticket cache or explicit credentials)
- **OAUTHBEARER (RFC 7628) / JWT** with the built-in in-memory **OAuth2 / JWT Token Helper** (`Client Credentials`, `Resource Owner Password`, or static JWT) and optional proactive `AUTH (0x19)` re-authentication before token expiry
- **SASL PLAIN**, **SASL EXTERNAL (mTLS)**, or **Custom** static method and Base64 data

![Authentication options with SCRAM-SHA-256 and OS key store](/screenshots/conn-auth-scram.png)

Use **Save password in OS key store** or `${ENV_VAR}` placeholders so secrets never end up in plaintext JSON or exported connection files.

## 3. Verify CONNACK, JWT claims, and AUTH packets

- Check **Response → Overview** for broker capabilities (`Max QoS`, `Retain`, `Wildcard Subscriptions`, `Shared Subscriptions`) and negotiated session limits.
- Check **Response → Authentication** to inspect decoded JWT claims (`exp`, `iss`, `sub`, `aud`, scopes, roles) without exposing raw signatures.
- Turn on **Packet Inspector** *before* clicking Connect to see the exact `CONNECT`, `AUTH`, and `CONNACK` exchange on the wire. Leave **Mask credentials** enabled so passwords and bearer tokens are masked while SCRAM/Kerberos handshakes remain readable.

## Related Features

- [Connections, TLS & Authentication](/features/connections-security)
- [Packet Inspector & Credential Masking](/features/packet-inspector)
