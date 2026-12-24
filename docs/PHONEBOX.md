<p align="center"><b>English</b> · <a href="PHONEBOX.es.md">Español</a></p>

# 📱 See your glucose on an Android phone with PhoneBox (optional)

GlucoWin can send your glucose and your alarms to an **old Android phone** on your desk, turned into an extra screen with **[PhoneBox](https://github.com/ersinkoc/phonebox)**.

It is **completely optional** and **off by default**: if you don't turn it on, GlucoWin works exactly as before.

> PhoneBox is a free project (MIT license) by **[@ersinkoc](https://github.com/ersinkoc)**, independent of GlucoWin. Thanks for making it. 💙

---

## How it works

```
Your sensor (LibreLinkUp, Dexcom, Medtrum, Nightscout)
        │  GlucoWin reads it as always
        ▼
GlucoWin (on your PC)
        │  hands each new reading to PhoneBox, on the same PC
        ▼
PhoneBox (on your PC)
        │  sends it over the USB cable (or Wi-Fi)
        ▼
Your Android phone (full screen)
```

- GlucoWin **still does everything** (reading the data, alarms, the overlay). PhoneBox is only an **extra screen**.
- GlucoWin talks to PhoneBox at `http://127.0.0.1:8765`, which is **your own PC**: this does **not** send your glucose data to the internet.
- If PhoneBox is closed, GlucoWin ignores it and keeps working as usual.

### What the phone shows

| | |
|---|---|
| **Glucose value** | large, with the unit (mg/dL or mmol/L, the same as in GlucoWin) |
| **Colour** | 🟢 green inside your target range · 🟡 yellow outside it · 🔴 red at *Very low* or *Very high* (your alarm levels) |
| **Below it** | trend arrow, delta and the time of the reading |
| **Alarms** | when GlucoWin raises an alarm, the phone **vibrates, lights up the screen** and shows it (the **Test** button on the *Alarms* page sends nothing to the phone) |
| **Old data** | if no new data arrives, the value **disappears** from the phone after GlucoWin's *Old value after* time (*Display* page, 10 min by default), so you never see an old number as if it were current |

---

## What you need

- A **Windows 10 or 11 PC** (x64 or ARM64) with **GlucoWin** (or GlucoPC 2.5 or newer, its name before version 2.8.0).
- An **Android 5.0+ phone** (Android 6 or newer is better) and a **USB data cable** (some cables only charge). Wi-Fi works too.

---

## Step 1 · Install PhoneBox on the PC

Open a normal **PowerShell** window (not "Run as administrator") and paste:

```powershell
irm https://raw.githubusercontent.com/ersinkoc/phonebox/main/setup.ps1 | iex
```

Setup downloads PhoneBox, checks that the file is the original, offers to install **adb** (Google's tool for connecting the phone over USB) and finally opens PhoneBox's settings in your browser.

> ⚠ PhoneBox is **not code-signed yet**, so Windows SmartScreen or your antivirus may warn. More information, other ways to install it and how to uninstall it: [PhoneBox installation guide](https://github.com/ersinkoc/phonebox/blob/main/docs/SETUP.md).

## Step 2 · Connect the phone

**Over USB (recommended):**

1. On the phone: **Settings → About phone** and tap **Build number** 7 times to turn on *Developer options*.
2. **Settings → System → Developer options** and turn on **USB debugging**.
   On Xiaomi / Redmi / POCO also turn on **Install via USB**.
3. Connect the phone to the PC with the cable and **unlock the screen**.
4. When **"Allow USB debugging?"** appears, tick *Always allow from this computer* and tap **Allow**.
5. If setup in step 1 did not install the app on the phone, open PhoneBox's settings (`http://127.0.0.1:8765`) and click **Settings → General → Install the phone app**.

**Wi-Fi only:** follow [PhoneBox's Wi-Fi & Tailscale instructions](https://github.com/ersinkoc/phonebox/blob/main/docs/SETUP.md#wi-fi--tailscale).

## Step 3 · Add the "Glucosa y música" page in PhoneBox

1. Download **[phonebox-glucosa.json](phonebox-glucosa.json)** (the *Download raw file* button on GitHub).
2. Open PhoneBox's settings: `http://127.0.0.1:8765` (or double-click the PhoneBox tray icon).
3. Go to **Pages**, click **Import**, choose `phonebox-glucosa.json` and click **Save**.

You get a **Glucosa y música 🩸** page (you can rename it in Pages) with:

- your **glucose**, large, with the **clock** and date below it;
- the **music** playing on the PC, with cover art and controls (pause, next, volume);
- the current **weather** and the **next hours**.

For the weather of your city, search it in PhoneBox: **Settings → General → Weather**.

<details>
<summary><b>I'd rather add the widget by hand</b></summary>

In **Pages**, on any page, add the **Pushed value** widget (category *Web & data*) and set:

- **Key:** `glucosa`
- **Style:** *Big value*

Optionally add the **Notifications** widget as well to see the latest alarms.
</details>

## Step 4 · Turn on sending in GlucoWin

In GlucoWin, open the **General** page, find the **Send to phone (PhoneBox)** section and turn on **"Send glucose and alarms to PhoneBox"**.

When you turn it on, the latest value is sent right away (if it is recent). From then on every new reading appears on the phone within seconds. **Done!** 🎉

---

## Leave it as a fixed display (recommended)

These PhoneBox settings turn the phone or tablet into a display that runs by itself. They are in PhoneBox's settings (`http://127.0.0.1:8765`); remember to click **Save**.

| I want… | What to do |
|---|---|
| **the glucose page to come first** | In **Pages**, put it first in the list or choose it as the home page. The panel returns to it when you are not touching the screen. |
| **PhoneBox to be the first thing the phone opens** (when it starts and with the Home button) | In **Settings → General**, turn on the option that makes the panel the phone's **home screen**. The first time, the phone asks *"Select a home app"*: tap **PhoneBox**, then **Always**. |
| **it to connect by itself when the PC starts** | PhoneBox's setup offers *start with Windows*: say yes. Also turn on **Start when the PC starts** on GlucoWin's **General** page. With the phone plugged in over USB, PhoneBox wakes it and opens the panel by itself. |
| **it to stay connected even if the cable fails** | Turn on PhoneBox's Wi-Fi: **Settings → General → Wi-Fi & Tailscale → Let the phone connect without the USB cable**, **Save** and **Restart to apply**. With the phone plugged in over USB it gets paired: if the cable fails it switches to Wi-Fi by itself and back to USB when the cable works again. The phone and the PC must be on the **same Wi-Fi network**. When Windows asks about the firewall, allow PhoneBox on **private networks** (and mark your home Wi-Fi as a *Private network* in Windows). |

### What if I turn the PC off?

| Keeps working | Stops |
|---|---|
| The panel, the **clock** and the **weather** (the phone gets them from the internet over its Wi-Fi) | **Glucose** (GlucoWin reads it on the PC; after 10 min it disappears so no old value is shown) and **music** (it is the PC's music) |

When the PC starts again, everything comes back by itself. With the PC off, USB usually stops charging: if you want the phone to stay on, use a **charger**.

---

## Several people

If you follow several people (GlucoWin's **People** page), each one is sent with its own key:

| Person | Widget key |
|---|---|
| Main person | `glucosa` |
| Second person | `glucosa-2` |
| Third person | `glucosa-3` |
| … | … |

Add one **Pushed value** widget per person with their key. Everyone's alarms reach the **Notifications** widget with the person's name.

## Troubleshooting

| Problem | What to do |
|---|---|
| The widget says there is no data | Check that the GlucoWin option is **on**, that PhoneBox is **running** (tray icon) and that the widget's **key** is `glucosa`. Wait for the next reading (1–5 min). |
| The value appears and then disappears | GlucoWin is not getting new data from the sensor (check GlucoWin's dashboard). This is on purpose: the phone never shows old data. |
| The phone does not show up in PhoneBox | Check the cable (it must carry data), that **USB debugging** is on and that you tapped **Allow** on the phone. |
| **"Computer not connected"** now and then | It is almost always the **USB cable** (loose, faulty or on a hub). Try another cable or a port straight on the PC, and turn on PhoneBox's **Wi-Fi** as a fallback (see *Leave it as a fixed display*). |
| Yellow **"Outdated WebView"** warning | Update *Android System WebView* from Google Play. Android 5 has no more updates: tap the warning's **✕** and it won't come back. The panel works the same; some widgets may scale a little less well. |
| The phone's clock shows another time | It is the phone's time zone: **Settings → Date & time**, turn off *Automatic time zone* and pick yours. Android 5's list may not have your city: pick another one with the same time (for Spain: **Brussels**, **Berlin** or **Amsterdam**). |
| I want to stop using it | Turn the option off in GlucoWin. To remove PhoneBox: [uninstall PhoneBox](https://github.com/ersinkoc/phonebox/blob/main/docs/SETUP.md). |

## Privacy

- GlucoWin only sends to PhoneBox **on your own PC** (`127.0.0.1`): the value, unit, arrow, delta, time, the person's name (if you follow several people) and the alarm type. It **never** sends your passwords or accounts.
- PhoneBox passes it to the phone over USB, or over your local network if you turn on Wi-Fi. Which connections PhoneBox makes: [PhoneBox PRIVACY.md](https://github.com/ersinkoc/phonebox/blob/main/PRIVACY.md).

> ⚠ **GlucoWin is an independent, supplementary informational display.** It is not designed or intended for diagnosis, treatment decisions, primary glucose monitoring or emergency alerts. Keep using your official CGM app, receiver or meter. The phone is only a convenience display: do not make treatment decisions based only on this data.
