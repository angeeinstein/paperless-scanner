# Paperless Scan

Put one document in the feeder or on the glass, then press **Scan and review**. Check the page count, click through the thumbnails, and zoom in as needed. You can rotate, reorder, or remove pages before choosing **Send to Paperless**. Once you see **Imported into Paperless**, you can put the document away.

## Set up the scanner PC

1. Install the scanner driver for the Brother multifunction printer. Download **Paperless-Scan-Setup.exe** from the [latest release](https://github.com/angeeinstein/paperless-scanner/releases/latest) and run it. It installs the app for the current Windows user without administrator rights, adds a desktop shortcut, and opens **Paperless Scan**. The installer is not signed, so Windows may show a SmartScreen warning the first time. Choose **More info → Run anyway**.
2. Open **Settings** and choose the interface language. The first launch uses German on German-language Windows and English otherwise.
3. Use **Find scanners** and pick the printer. Start with **Windows scanner driver (WIA)**. If it cannot see the scanner or use its feeder, try **Manufacturer driver (TWAIN)** after installing Brother's driver. Choose the usual scan mode and paper size.
4. Open **Advanced Paperless setup** and choose **Add profile**. Enter a recognizable name, the server's base address, and the API token from **My Profile** in the account that should own the scans. Save the profile, then save Settings. An address with a subfolder, such as `https://example.com/paperless/`, works too. If Cloudflare Access protects the address, also follow [Cloudflare Access](#cloudflare-access).
5. Do one test scan with ordinary paper before archiving originals.

If you used the ZIP version before, install the app once with the setup file. It finds the existing settings and profiles. Then you can delete the old folder.

## Updates

The installed app looks for a new version on GitHub when it starts and every few hours after that. It downloads the version in the background and installs it when you close the app, so an update never interrupts a scan or an upload. If Windows shut down first, the app installs the update at its next start. Settings, profiles, and tokens are stored separately in `%LOCALAPPDATA%\PaperlessScan` and are kept.

Under **Updates** in Settings, you can turn automatic updates off or use **Check now**. By default, the app installs only full releases. Enable **Also install test versions (pre-releases)** on a PC that should try new versions first.

The ZIP version is for use without installation. It does not update itself. **Create desktop shortcut.cmd** in its folder adds a desktop shortcut.

## Cloudflare Access

The app cannot sign in through the Cloudflare Access login page, so it uses a service token instead:

1. In the Cloudflare Zero Trust dashboard, create a service token. Use one per PC, so that you can revoke a single PC later. Cloudflare shows the secret only once. Note when the token expires.
2. Add a policy with the action **Service Auth** to the Access application of Paperless and include the service token. Keep the existing login policy for browsers.
3. In the upload profile, open **Cloudflare Access (optional)** and enter the Client ID and Client Secret.

The token only gets the app past Cloudflare. Paperless still checks the API token. Both secrets are encrypted for the current Windows user.

## Family accounts and upload defaults

Create separate Paperless accounts and add a profile for each person who uses this Windows login. The **Send to** selector appears when there is more than one profile. Paperless assigns API uploads to the authenticated user by default. Paperless sharing permissions and workflows determine who can access the result and can change ownership. If family members should have private archives, use separate Windows logins or PCs when configuring their tokens, and check the owner and sharing on each account's first upload. [Paperless accounts and permissions](https://docs.paperless-ngx.com/usage/#users-and-permissions)

When you open a saved profile, Paperless Scan loads its tags and fields. Use **Load tags and fields** for a new connection or to refresh the list. Check any tags that should apply to every scan from that account, and optionally set one **Classification field** and its initial value. You can use a yes/no, short-text, or dropdown field that already exists in Paperless. For example, choose **Reviewed → No**, or assign a status dropdown value such as **Needs review**. Leave the classification field unset until your workflow is ready. This is a fixed upload default. OCR, automatic matching, and server-side workflows are handled by Paperless.

The account needs permission to add documents and see its import tasks. Loading upload defaults also needs access to the matching tags and custom field definitions. Check that the first upload receives the expected value, especially if your Paperless version predates custom field values on upload. [Paperless upload API](https://docs.paperless-ngx.com/api/#posting-documents)

## Sorting questions

In an upload profile, enable **Ask sorting questions before sending**. The app asks who sent the document, what it is about, and what date appears on it. Free text and **I don’t know** work for every question. Typing a sender offers up to three matches from the account’s Paperless correspondents when its token has access to that catalog. You can keep your own wording. Use the profile’s normal classification default to start these documents at a status such as **Ungeprüft**.

Once Paperless confirms the import, the app adds the answers to the document as a note, written by the account that uploaded it. Questions answered with **I don’t know** are left out. In Paperless-ngx 3.4.2, an ordinary search does not match notes; use `notes:word` to search them. The account must be able to change the document and to view and add notes. A workflow that assigns another owner can take that access away.

Until the note is added, the answers are kept in `%LOCALAPPDATA%\PaperlessScan\classification-outbox` as one small JSON file per upload, without the PDF or any token. If the app was closed or offline, it tries again at the next start with the same upload profile.

## Scan modes

| Mode | How to use it |
|---|---|
| Feeder · one-sided | Load all the sheets of one document. The feeder makes one PDF from the stack. |
| Scanner glass · one page | Place one sheet on the glass. |
| Scanner glass · multiple pages | Start with the first sheet. Follow the prompts until all sheets are scanned. |
| Feeder · two-sided | Load the stack on a scanner with a duplex feeder. |
| Feeder · flip the stack | Scan the fronts, then turn the stack over as prompted. The last sheet from the first pass must feed first on the second pass. |

For two-pass scanning, test with two sheets marked **Front 1**, **Back 1**, **Front 2**, and **Back 2**. Follow the feeder's face-up or face-down marking. If the backs consistently emerge upside down, enable **Turn back pages 180° in two-pass mode** in Settings. Paperless Scan checks that both passes captured the same number of sheets and warns when scans on the second pass resemble the fronts. Similar forms can trigger the warning, so the app asks before using those pages.

Scans use 300 dpi. Small tilts are straightened by the scanner library. The included Tesseract model detects sideways or upside-down text locally and rotates pages when the estimate is confident. Blank pages, photos, and pages with little text may have too little evidence for automatic rotation. Paperless-ngx does the document OCR and indexing.

New scanner setups have **Review scanned pages before sending** enabled. Turn it off in Settings to use **Scan and send** for one-click uploads. If the whole scan looks blank, the app still pauses for review.

From 1 December to 6 January, the start screen shows a small Christmas scene. Turn it off with **Christmas theme** in Settings.

## If something needs attention

- The app checks for import confirmation for up to 20 minutes. Choose **Check later** to pause waiting, then **Check import** to check the same Paperless task again.
- An upload or import error leaves the pages open. You can save the PDF, review and rotate pages, or retry when appropriate. Keep the app open while resolving the error.
- **Import a file** shows JPEG, PNG, TIFF, and BMP pages in the review screen. For an existing PDF, choose **Open PDF to review** to inspect it in your Windows PDF viewer before sending the original.

## Build from source

For hardware-free scanning tests, see the [Paperless Virtual Scanner](tools/VirtualScanner/README.md).

On Windows with the .NET 10 SDK:

```powershell
dotnet publish PaperlessScan.csproj -c Release -r win-x64 --self-contained
```

The app is in `bin/Release/net10.0-windows/win-x64/publish`. Keep the published files together.

## Build and release on GitHub

GitHub Actions builds the installer and a self-contained Windows x64 ZIP on each push to `main`. Download them from the **Artifacts** section of the latest successful **Build Windows** run.

To prepare a release, open **Actions → Build Windows → Run workflow**, select `main`, and enter a version such as `0.1.0-alpha.1`. GitHub builds the installer, the update package, the standalone app ZIP, and the virtual scanner kit. It attaches them to a draft under **Releases** and generates release notes. Review the draft there and click **Publish release** when it is ready. Leaving the version empty builds only the installer and the standalone ZIP. Pushing a version tag such as `v0.1.0-alpha.1` also prepares a draft.

Publishing also delivers the update to installed copies:

- A version with a suffix, such as `1.1.0-beta.1`, becomes a pre-release. Only PCs that accept test versions install it.
- A version without a suffix, such as `1.1.0`, becomes a full release. Every PC with automatic updates installs it.
- Each version must be higher than the last one. Keep `releases.win.json` and the `.nupkg` file attached, because the app reads them.

The app uses [NAPS2 SDK](https://www.naps2.com/sdk) for scanning, [Velopack](https://velopack.io) for installation and updates, the [Paperless-ngx REST API](https://docs.paperless-ngx.com/api/) for upload and task status, and Tesseract's Apache-licensed [orientation model](https://github.com/tesseract-ocr/tessdata_fast/tree/4.1.0).

The Windows package includes unmodified [NAPS2 SDK 1.6.1 components](https://github.com/cyanfish/naps2/tree/c6c762214293097c522fc1b7656f106fbb66a7f2) and the [NAPS2 Tesseract 1.4.0 build](https://github.com/cyanfish/naps2-tesseract/tree/95d99470446d1b87610d20dab8b9ab277b39e5dc).
