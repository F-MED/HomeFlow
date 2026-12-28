# Optional integrations

Set credentials in the private server environment. Apply changes with `docker compose up -d app` and pair again if prompted. Test with fictional content and a dedicated test device. Never send PINs or financial statements to the chat.

## WhatsApp Cloud API

Start with direct messages. Configure the Meta application, business number and webhook subscription for messages. Record the phone **ID**, app secret, access token and a random webhook verification token. Use comma-separated sender identifiers exactly as received from WhatsApp, typically country code followed by digits.

```dotenv
WA_PHONE=<phone-number-id>
WA_SECRET=<meta-app-secret>
WA_TOKEN=<cloud-api-token>
WA_VERIFY=<random-verification-token>
WA_MEMBERS=<allowed-sender>,<another-allowed-sender>
GRAPH_VERSION=v24.0
WA_GROUP=
WA_VISION=false
REMIND_TO=
```

1. Route a dedicated public HTTPS endpoint through a private tunnel or reverse proxy to `http://127.0.0.1:5081/webhooks/whatsapp` on the server. Keep the original body bytes and signature header intact. Use a proxy that forwards the content length. Never forward ports 5080 or 8443 to the internet.
2. Register that exact HTTPS path with the verification token. Test the GET challenge and a signed POST. The application verifies the signature, destination ID and allowlisted sender. Check that `/api/home` returns 404 through the public route.
3. From a linked phone, send `lista` or `hoje`. Send `Comprar 2 L leite e ovos` and check the draft before replying `sim`. Try `Já comprei o leite` with a single open match. The English equivalents include `list`, `today`, `buy eggs`, `yes` and `cancel`.
4. Send a JPEG with the caption `Trocar filtro amanhã às 10h`. Review the proposed deadline and reply `sim` to create the card. A new request replaces the sender's draft in that chat. A confirmation after 15 minutes expires. Use `cancelar` to discard the draft. Task images are shared with other paired devices. An uploaded file can remain stored after cancellation.
5. For receipt matching, enable vision and use a caption beginning with `recibo`. Review every suggested product. A receipt confirmation requires one exact open match per product. It only checks off purchases. The receipt image with that caption is excluded from board photo storage. Do not enable vision without considering which provider will receive images.

**Groups** require eligibility under [Meta's Groups API](https://developers.facebook.com/documentation/business-messaging/whatsapp/groups/). Verify Official Business Account eligibility and supported message types first. Configure `WA_GROUP` only for a supported group ID and keep the individual sender allowlist. An existing personal chat may be ineligible. Replies to group requests are visible to that group.

**Reminders** are opt-in. Set `REMIND_TO` only to a consenting recipient eligible for messaging. The worker checks overdue open tasks every five minutes. Delivery uses text messages and is subject to Meta's messaging window and account restrictions. Template-based outbound campaigns are outside this implementation. Leaving this value empty disables outbound reminders. An unavailable provider can delay or prevent a reply.

## Voice, images and language

The tablet accepts typed requests and microphone dictation with an editable preview. The browser recognizer asks for consent and may use its vendor's cloud. Hands-free listening is opt-in per session, uses the configured wake phrase in a foreground browser, and can be muted. Leaving the page stops listening. Test microphone permissions, mounting distance, power saving and screen blanking on the real tablet. Android background listening is not guaranteed.

For local-only transcription, configure a local provider and use tap-to-talk. Leave browser wake listening disabled. The server supports independently selected OpenAI-compatible endpoints. Give each the base URL through the API prefix, token if needed and model name. A URL like `http://model:8000/v1` must resolve **from the app container**. Use HTTPS for remote hosts.

| Variables | Request | Sent data |
| --- | --- | --- |
| `SPEECH_URL`, `SPEECH_TOKEN`, `SPEECH_MODEL` | `POST audio/transcriptions` | Recorded WebM or Ogg, including WhatsApp audio |
| `LANGUAGE_URL`, `LANGUAGE_TOKEN`, `LANGUAGE_MODEL` | `POST chat/completions` with JSON replies | Local time and request text for interpretation |
| `VISION_URL`, `VISION_TOKEN`, `VISION_MODEL` | `POST chat/completions` with image input | Caption and photo when `WA_VISION=true` |

No automatic cloud failover is configured. Without language inference, deterministic parsing handles common Portuguese and English requests. Manual entry stays available. Voice and chat can propose household tasks, shopping and maintenance. They cannot authorize a ledger write or smart-device operation.

## Smart home

The direct adapter uses the [Home Assistant REST API](https://developers.home-assistant.io/docs/api/rest/). Create a dedicated credential, list each entity once and start read-only. Every paired user may see the listed states.

```dotenv
HA_URL=http://homeassistant.local:8123/api
HA_TOKEN=<private-token>
DEVICES='[{"label":"Kitchen","entity":"light.kitchen","provider":"Home Assistant","allowControl":false}]'
```

Check reachability from Docker and verify that the displayed state matches the physical entity. Enable `allowControl` only for individually approved lights and switches. Changing state requires an administrator PIN. The provider field labels the entity. Connect [SmartThings](https://www.home-assistant.io/integrations/smartthings/) through Home Assistant and share eligible entities through its [Alexa](https://www.home-assistant.io/integrations/alexa.smart_home/) or [Google Assistant](https://www.home-assistant.io/integrations/google_assistant/) integration. These platforms require their own setup. HomeFlow does not supply a native skill or a public control endpoint.

## Private finance import

Enable finances, create an account and select it. Paste one semicolon-delimited row per transaction without a header. Use ISO dates, decimal points, positive income and negative expenses. Review the preview before saving.

```text
2026-06-05;Groceries;-136.40;Food
2026-06-08;Refund;12.00;Food
```

The ledger uses BRL. Avoid importing the same file twice. Imports are manual and there is no automatic bank connection. Disabling the module retains previous entries.
