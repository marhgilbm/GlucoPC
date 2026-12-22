# GlucoWin — Privacy Policy

**Version:** 1.3  
**Effective date:** 2026-12-21  
**Project maintainer:** Marhgil Macuha, Alberta, Canada  
**Official project:** https://github.com/marhgilbm/GlucoWin  
**Website:** https://glucowin.macuha.com/  
**Contact:** marhgilca@macuha.com

This Privacy Policy explains what information the official GlucoWin desktop application (the “App”) handles, where it is kept, when it leaves your computer and the choices you have. It describes the App as it currently works. It is separate from the GlucoWin Terms and Conditions; accepting those Terms is not consent to anything this policy does not describe.

## 1. Summary

- The Maintainer does not run a server for GlucoWin and does not receive your glucose readings, account credentials, settings or acceptance records.
- The App downloads your readings from the glucose data service you choose and keeps them on your own computer.
- The App sends no analytics, advertising or usage data.
- Information leaves your computer only through the connections described in section 4, or when you choose to export, back up, share or send it.

## 2. Information the App keeps on your computer

All of the following is stored in your Windows user profile, in the folder `%APPDATA%\GlucoWin` (or a folder you choose for a portable setup):

1. **Settings,** including the names you give to the people you follow, display, alarm and integration choices.
2. **Data source credentials** (usernames, passwords, tokens and server addresses), encrypted with your Windows account (Windows DPAPI). They can only be decrypted by the same Windows account on the same computer.
3. **Glucose history** for each person you follow (time and glucose value of each reading). By default it is encrypted with a key protected by your Windows account. Encryption can be turned off in *General → Data*. If encryption cannot be used, the App does not silently switch to plain text: it shows a warning and asks you first. When you change the service, account, server or patient of a connection, the App does not add the new readings to the earlier history: by default it starts a separate history and keeps the earlier one on your computer, unused and not shown, unless you choose to continue it (only for the same person) or delete it.
4. **A diagnostic log** (`log.txt`). It is designed not to contain glucose values, passwords or tokens, and it removes the names and e-mail addresses you entered. It is rotated automatically and you can delete it in *General → Data*.
5. **A record of your acceptance of the Terms** (`legal-agreements.json`), described in section 5.
6. **A history integrity record** (`integrity.json`): which parts of a history could not be read, when, and why (for example a damaged or unreadable file), so the App can tell you that readings are missing. It contains no glucose readings.
7. **Deletion records** (one `.deleted.json` file per deleted history): the time up to which that history's readings were deleted and whether the deletion has finished, so deleted readings are not downloaded again and an interrupted deletion is completed later. They contain no glucose readings.
8. **Recovery copies** of history files that could not be read, kept exactly as they were (an encrypted file stays encrypted) in the same folder, so readings are not lost by accident. The App never deletes them on its own.
9. **Pictures and sounds you choose** for the background or alarms. The App checks them and keeps its own copy, so the original file is no longer used.

## 3. Information you choose to share

- **CSV exports and history backups** are saved where you choose. They are **not encrypted**. Protect them and any copies. If part of a history could not be read, the App tells you before saving and names the file `-partial`.
- **Settings exports** do not contain usernames, passwords, tokens, sign-in sessions, patient IDs, or sign-in details inside server addresses. **Importing settings** never turns on consent or less secure connections by itself, and asks you before applying changes that make the App less private. An imported connection continues an existing history only if it is verifiably the same account and server; otherwise it starts a new history, and the App lists this before anything is saved.
- **History backups** also include histories that no connection uses any more. **Restoring a backup** shows each person in the file and where their readings will go before anything is written.
- **Send to phone (PhoneBox),** if you turn it on, passes readings, names and alarm information to the PhoneBox program on the same computer (`127.0.0.1`). PhoneBox then delivers them to your phone under its own terms and privacy practices.
- **Screenshots, screen sharing and recordings** can show your readings. By default the App asks Windows to keep its windows out of screen sharing and screenshots. This is best effort and cannot be guaranteed.
- **Support requests and problem reports** you send contain whatever you include. Do not post passwords, tokens, glucose readings or other health information in public issue trackers.

## 4. Network connections

The App connects only to:

1. **The glucose data service you choose and sign in to** (LibreLinkUp/LibreView, Dexcom Share, Medtrum EasyFollow/EasyView, Nightscout or a compatible local server), to read glucose data from your account. Your credentials are sent only to that service. These services operate under their own terms and privacy policies. Connections to a server on this computer (for example a local Nightscout or PhoneBox) go directly, never through a proxy.
2. **PhoneBox on the same computer,** only if you turn on *Send to phone*.
3. **GitHub** (`api.github.com`, `github.com` and GitHub's download servers), about once a day, to check whether a newer release exists, and to download it only after you agree. The request carries the App's version number and no personal or glucose data. Like any website, GitHub can see your computer's IP address. You can turn this off in *General → Updates*.

The App does not open pictures or sounds from network folders (`\\server\share`), so choosing one never makes Windows connect to another computer.

The *Donate with PayPal* button opens PayPal's website in your browser; the App sends PayPal nothing. Any donation is handled by PayPal under its own terms and privacy policy.

## 5. Terms acceptance record

When you accept the Terms, the App saves a small record on your computer in `legal-agreements.json`. The record is protected with your Windows account (Windows Data Protection), so other Windows accounts and copies of the file on another computer cannot read it. For each acceptance it contains only:

- the Terms version, language, effective date, whether that version was approved or a draft, and a SHA-256 fingerprint of the exact text you accepted;
- the date and time of acceptance (UTC, from your computer's clock);
- the App version;
- that you checked both acceptance boxes, and how (in the App).

It does not contain your name, e-mail address, account details, passwords, IP address, computer name, Windows account identifier or glucose readings. It is never sent anywhere. It is not included in settings exports or history backups, and acceptance cannot be imported from another computer or Windows account.

The record is controlled by you and can be deleted at any time. Because it is protected, it cannot be read or edited by hand, and a record that has been changed or cannot be read is never treated as an acceptance. It cannot prove who accepted the Terms or guarantee enforceability. You can view or export a receipt of it in *General → About*. If you delete it, the App asks you to accept the Terms again before it starts monitoring; your settings and history are not affected.

## 6. Retention and deletion

- **Glucose history** is kept for the period you choose in *General → Data → Keep history for* (unlimited by default) and can be cleared there. Clearing it deletes the history of every person, including earlier histories that no connection uses any more. An earlier history kept after a change of account is kept until you delete it.
- **Deletion records** are kept so that deleted readings are not downloaded again. They contain no readings and are removed with the `%APPDATA%\GlucoWin` folder.
- **Recovery copies** are kept until you review or delete them in *General → Data → Recovery copies*. When you delete your whole history, the App asks whether to delete them too. The integrity record keeps a short list of what went missing, without readings, so later copies can say when a history is incomplete.
- **The log** is rotated automatically and can be deleted in *General → Data*.
- **The acceptance record** keeps up to your 50 most recent acceptance events, until you delete it. If your computer had an unprotected record from an earlier App version, a copy of it is kept once, as it was, when you accept again (`legal-agreements.legacy-v1.json`). A record that could not be read is moved aside rather than erased, and only the 3 most recent of those are kept. Deleting the acceptance record in *General → About* also deletes these copies.
- **Uninstalling** the App removes the program and its shortcuts, and asks whether to also delete the `%APPDATA%\GlucoWin` folder (settings, credentials, history, deletion records, recovery copies, the log and the acceptance record). The answer is *No* unless you choose otherwise. You can also delete that folder yourself.

## 7. Security

The App uses Windows account encryption for credentials and, by default, for history; HTTPS for internet services; refuses data files that are links; and verifies signed update manifests before installing updates. Windows account encryption depends on your Windows account: if an administrator resets your Windows password, or the folder is copied to another computer, the App may no longer be able to read encrypted history. It then keeps the files as recovery copies and lets you start with a new key. No protection is complete: malicious software running under your Windows account, someone using your unlocked computer, or unencrypted exports can expose your information. To report a security issue privately, see https://github.com/marhgilbm/GlucoWin/blob/main/SECURITY.md.

## 8. Other people's information

Only add another person, or connect another person's account, when you have their permission or legal authority to do so.

## 9. Children

The App does not ask for age, date of birth or identity documents. A parent or guardian who follows a child's readings is responsible for doing so lawfully and for protecting that information on their computer.

## 10. Your rights

Because the Maintainer does not receive the information described in sections 2 and 5, you can access, correct, export or delete it yourself on your computer. If you have a privacy question or complaint, or believe the Maintainer holds personal information about you (for example from a support request or donation), contact the Maintainer at the address below. Nothing in this policy limits your rights under applicable privacy laws.

## 11. Changes to this policy

Material changes will be announced in the App or on the official website, and the version and effective date above will change. Earlier versions remain available on the official website.

## 12. Contact

**Maintainer:** Marhgil Macuha  
**Jurisdiction:** Alberta, Canada  
**Privacy contact:** marhgilca@macuha.com  
**Security reports:** https://github.com/marhgilbm/GlucoWin/blob/main/SECURITY.md
