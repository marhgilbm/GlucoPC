# Setting up your data source

GlucoWin doesn't talk to your sensor directly. It reads your glucose from the **cloud service** your sensor already uploads to, or from a **Nightscout** server. This guide shows how to connect each one, step by step.

> ⚠ GlucoWin is an independent, supplementary informational display. It is not designed or intended for diagnosis, treatment decisions, primary glucose monitoring or emergency alerts. Keep using your official CGM app, receiver or meter.

## Which source should I choose?

| Your sensor | Choose in GlucoWin | Account you sign in with |
|---|---|---|
| FreeStyle Libre 1, 2, 3 | **LibreLinkUp (FreeStyle Libre)** | A **LibreLinkUp** (follower) account |
| Dexcom G6, G7, ONE | **Dexcom Share** | The **sensor wearer's** Dexcom account |
| Medtrum (TouchCare Nano) | **Medtrum EasyFollow** | A **Medtrum EasyFollow** (follower) account |
| Any sensor that uploads to Nightscout | **Nightscout / Juggluco / xDrip+** | Your Nightscout address and API secret |
| A sensor read by Juggluco or xDrip+ on your Android phone | **Nightscout / Juggluco / xDrip+** | The phone's local address |
| Ottai | **Nightscout / Juggluco / xDrip+** | See [Ottai](#ottai) |
| No sensor, just trying GlucoWin | **Demo (test values)** | None |

## The same first steps for every source

1. Open GlucoWin and click **Data source** in the left menu.
2. Under **Connection**, open the **Source** list and choose your source. The fields for that source appear below it.
3. Fill in the fields as described in your source's section below.
4. Click **Save and connect** at the bottom of the page.
5. Look at **Status → Connection**. Within a minute it should say **Connected**, with your latest value and how long ago it was measured. If it shows an error instead, see [Troubleshooting](#troubleshooting).

Your password is stored encrypted with your Windows account. It never leaves your PC except to sign in to the service you chose.

**Changing the connection later:** nothing changes until you click **Save and connect**. If you leave the page or close GlucoWin first, it asks whether to apply or discard your changes, and your current connection keeps working meanwhile.

If you change the source, account, server, patient, or a Nightscout address, API secret or token, and there are readings in the current history, GlucoWin asks what to do with it:
- **Start a new history for this connection** (recommended): the current history stays on your PC, unused.
- **It's the same person: keep using the current history**: choose this only if both connections are really the same person. GlucoWin asks you to confirm.
- **Start a new history and delete the current one from this PC**: GlucoWin asks you to confirm separately.

A new password for the same account keeps the history, without asking.

**Optional settings** (under **Connection**):
- **Polling interval**: how often GlucoWin asks for a new value. 1 minute is the default.
- **Delay after a new value**: how long GlucoWin waits after a new value before asking again. The default is fine for most people.

---

## FreeStyle Libre (LibreLinkUp)

GlucoWin signs in as a **LibreLinkUp follower**, the same way a family member's phone does. You need a LibreLinkUp account that follows the sensor wearer.

### If someone already follows you with LibreLinkUp

You can use their LibreLinkUp email and password, or create a second LibreLinkUp account just for GlucoWin (recommended, so GlucoWin doesn't depend on someone else's account).

### Create a LibreLinkUp account for GlucoWin (one time)

1. On a phone, install the **LibreLinkUp** app and create an account with an email you can access. It can be your own email, but it must be a **different account** from the one in your Libre app.
2. In the sensor wearer's **FreeStyle Libre app**, open the menu, find **Share** or **Connected apps**, choose **LibreLinkUp**, and add a connection with that email.
3. Open the invitation in the LibreLinkUp app and **accept** it. You should now see the glucose there.
4. You can uninstall LibreLinkUp from the phone afterwards if you like; GlucoWin only needs the account.

### In GlucoWin

1. **Source**: *LibreLinkUp (FreeStyle Libre)*.
2. **Email** and **Password**: the LibreLinkUp account from above.
3. **Server**: *Global (libreview.io)*, unless your account is in Russia: then *Russia (libreview.ru)*. GlucoWin finds your region by itself.
4. **Accept terms and privacy for me**: off by default. When Abbott asks you to accept new terms of use or its privacy policy, the connection pauses until you accept them yourself in the LibreLinkUp app. Turn this on only if you've read them and want GlucoWin to accept future changes on your behalf. (Older versions turned this on by default; after updating it is off for everyone until you turn it on.)
5. **Patient**: leave *Automatic (the first one)* if the account follows only one person. If it follows several, click **Search** and choose who to show. With *Automatic*, GlucoWin remembers the person it found the first time; if the account later follows someone else instead, it stops and asks you to choose again.
6. Click **Save and connect**.

---

## Dexcom (Dexcom Share)

GlucoWin signs in with the **sensor wearer's own Dexcom account**, the one used in the Dexcom G6, G7 or ONE app. A Dexcom *Follow* account does **not** work.

> **Your main Dexcom password.** Dexcom's sharing service only accepts the main account, so GlucoWin needs its password. It's stored encrypted with your Windows account and only sent to Dexcom. If you'd rather not enter it, upload your Dexcom data to [Nightscout](#nightscout) and use that instead.

### Before you start (one time)

1. In the Dexcom app, open **Share** (sometimes under *Connections*) and turn sharing **on**.
2. Invite **at least one follower**, for example a family member or your own second phone, and make sure the invitation is accepted. Dexcom only sends data to its sharing service while someone follows you.

### In GlucoWin

1. **Source**: *Dexcom Share*.
2. **Username**: the Dexcom account's username or email. If you sign in to Dexcom with a phone number, include the country code (for example `+15551234567`).
3. **Password**: the Dexcom account's password.
4. **Server**: *Outside the US* for most of the world, *US* for accounts in the United States, *Japan* for accounts in Japan.
5. Click **Save and connect**.

---

## Medtrum (EasyFollow)

GlucoWin signs in as a **Medtrum EasyFollow follower**.

### Before you start (one time)

1. On a phone, install the **Medtrum EasyFollow** app and create an account.
2. In the sensor wearer's Medtrum app, invite that EasyFollow account to follow, and accept the invitation in EasyFollow. You should see the glucose there.

### In GlucoWin

1. **Source**: *Medtrum EasyFollow*.
2. **Username** and **Password**: the EasyFollow account.
3. **Server**: *Europe (medtrum.eu)* for European accounts, *Global (medtrum.com)* for the rest of the world.
4. **Patient**: leave *Automatic (the first one)*, or click **Search** and choose if the account follows several people. As with LibreLinkUp, GlucoWin remembers the person and asks again if the account starts following someone else.
5. Click **Save and connect**.
6. GlucoWin reads the value Medtrum is sending and asks whether it matches what your Medtrum app shows right now (Medtrum doesn't say whether it sends mmol/L or mg/dL). Compare it with the app and click **Yes** if it matches. If it doesn't, wait until the app shows a new reading and click **Check with my app...** next to **Unit of Medtrum values**. Until the unit is confirmed, or you choose mmol/L or mg/dL there yourself, GlucoWin shows no Medtrum readings for this connection. You can check or change the unit at any time there.

---

## Nightscout

Use this if your glucose already goes to a Nightscout site (from xDrip+, Juggluco, AndroidAPS, Loop, a bridge, or your sensor's own app).

### In GlucoWin

1. **Source**: *Nightscout / Juggluco / xDrip+*.
2. **URL**: your Nightscout address, for example `https://mysite.example.com`. Sites on the internet must use `https://`: GlucoWin only accepts `http://` for this PC or an address on your home network written as an IP address (like `192.168.1.50`) or `localhost`; a name such as `mypi.local` needs `https://`. Don't put the token or a password in the URL (no `?token=`); use the fields below.
3. Give GlucoWin permission to read, in one of two ways:
   - **API secret**: your Nightscout API secret (the one set when the site was created). GlucoWin never sends it as plain text, only as the hash Nightscout expects.
   - **Access token** (safer, read-only): in Nightscout, open **Admin tools**, add a subject with the **readable** role, and copy its token into **Access token**. Leave **API secret** empty.
   - If your site is public (readable without a password), you can leave both empty.
4. **Read IOB and COB**: leave on to also show insulin and carbs on board, if your Nightscout has them.
5. **Accept invalid certificates**: leave **off** for a normal Nightscout site. It only ever applies to `localhost` or a home-network IP address (like `192.168.1.50`), never to a name or a site on the internet.
6. Click **Save and connect**.

---

## Juggluco or xDrip+ on your Android phone (same Wi-Fi)

If Juggluco or xDrip+ reads your sensor on an Android phone, GlucoWin can read the values straight from the phone over your home Wi-Fi. No Nightscout site is needed. Both apps include a small web server that answers like Nightscout.

### On the phone

The exact names can differ slightly between versions.

- **Juggluco**: open **Settings**, turn on the **Web server**, and turn off **Local only** (otherwise only the phone itself can connect). The port is `17580`. If you set a secret there, note it.
- **xDrip+**: open **Settings → Inter-app settings**, turn on **xDrip Web Service**, and allow access from other devices (**Open Web Service**). The port is `17580`. If xDrip+ asks for an API secret, note it.

Then find the phone's **Wi-Fi IP address**, usually under the phone's Wi-Fi settings → your network → details. It looks like `192.168.1.50`.

### In GlucoWin

1. **Source**: *Nightscout / Juggluco / xDrip+*.
2. **URL**: `http://` + the phone's IP + `:17580`, for example `http://192.168.1.50:17580`.
3. **API secret**: the secret you set in Juggluco or xDrip+, if any.
4. Click **Save and connect**.

**Good to know:**
- **Same network:** the PC and the phone must be on the **same Wi-Fi network**.
- **Fixed address:** if the phone's IP address changes, update the URL. Because another phone could have that address, GlucoWin then asks what to do with the history: if it's still your phone, choose **It's the same person: keep using the current history**. Your router can usually reserve a fixed address for the phone, so this doesn't happen.
- **Security:** this is a plain `http://` connection, so others on the same network could see the secret. Use it only on a home network you trust.

---

## Ottai

Ottai doesn't offer a public service that other apps can read from. Its family-follow app, **Ottai Share**, uses Ottai's private servers, which GlucoWin can't connect to. There are two ways to get Ottai readings into GlucoWin:

1. **Through Nightscout.** Ottai's privacy policy lists **Nightscout** among the platforms its app can share glucose data with. If your Ottai app has a Nightscout setting, enter your Nightscout site's address and API secret there, then set up GlucoWin as in [Nightscout](#nightscout). (We haven't been able to confirm the exact steps in the Ottai app. If you find them, please tell us in an [Issue](https://github.com/marhgilbm/GlucoWin/issues).)
2. **Through Juggluco or xDrip+ on Android.** Some versions of Juggluco (such as the community version *JugglucoNG*) and xDrip+ can receive Ottai readings. Then follow [Juggluco or xDrip+ on your Android phone](#juggluco-or-xdrip-on-your-android-phone-same-wi-fi).

---

## Demo (no sensor)

Choose **Demo (test values)** and click **Save and connect**. GlucoWin makes up glucose values that move up and down, so you can try the overlay, the colours and the alarms without any account.

---

## Several people

To follow more than one person (for example your children), open **People** in the left menu and turn it on. Each person gets the same fields as above, with their own account or server. Changes on this page also apply only when you click **Save and connect**, and changing a person's account asks about their history in the same way (see [Changing the connection later](#the-same-first-steps-for-every-source)).

---

## Troubleshooting

**"Wrong user or password"** or similar:
- Check the email or username and password by signing in to the phone app with them.
- **Dexcom:** make sure you use the **sensor wearer's** account, not a Dexcom Follow account, and that **Server** matches the account's country.
- **Medtrum:** make sure **Server** matches the account's region. If GlucoWin says a Medtrum value doesn't fit the unit set for it, click **Check with my app...** on **Data source** and compare the value with your Medtrum app.

**Connected, but no new values:**
- **Dexcom:** Share must be on in the Dexcom app and at least one follower must have accepted.
- **LibreLinkUp:** open the LibreLinkUp app once. If it asks you to accept new terms, accept them (or turn on **Accept terms and privacy for me**).
- **Patient:** if the account follows several people, click **Search** next to **Patient** and choose the right one.
- **Sensor app:** the sensor wearer's phone must be online for new values to reach the cloud.

**Juggluco / xDrip+ on the phone doesn't connect:**
- Check that the PC and the phone are on the same Wi-Fi network, and the IP address and port (`17580`) are right.
- In Juggluco, **Local only** must be off. In xDrip+, the web service must allow other devices.
- Test the address in a browser on the PC: `http://192.168.1.50:17580/api/v1/entries/sgv.json` (with your phone's address) should show some text with your readings.

**Nightscout doesn't connect:**
- Open your Nightscout address in a browser on the PC to check that the site works.
- If you use a token, check that its subject has the **readable** role.

**Still stuck?** Open **General → Data → Open folder** and look at `log.txt`, which describes each connection attempt (it never contains your password). You can also open an [Issue](https://github.com/marhgilbm/GlucoWin/issues), describing your source and the error, but **never include your password or personal data**.
