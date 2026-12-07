# Publishing FontA in the Microsoft Store

The Microsoft Store is the free way to get FontA past Windows SmartScreen and Smart App Control: Microsoft signs every
package it accepts, so you do not buy or manage a certificate. FontA can be built as a Store package with one command.

> **Status:** the package builds, and the code that adapts FontA to run as a package is in place and unit-tested for the
> normal build. **It has not yet been run as an installed package.** Windows will not install an unsigned package that
> contains programs, and a local test needs Windows *Developer Mode* (a setting only you should switch on). Run the
> first build on a PC with Developer Mode, or rely on Microsoft's pre-certification and the Store's test channel
> (package flighting) before the public release.

## What is different in the Store version

A packaged app runs with a few rules the normal installer build doesn't have, so the Store version differs slightly:

| Feature | Store version | Why |
|---|---|---|
| Browse, preview, favorites, tags, collections, activation, "Always", document checking, unused-font deactivation | Expected to work the same (to be confirmed in the first package test) | Activation uses Windows' own font API, which a full-trust package may call |
| **Install** (register a font permanently with Windows) | Not offered | It writes to the registry, and Windows sandboxes a package's registry writes, so Windows would never see the font |
| **Start on system start** / **Start hidden** | Works, through a Windows startup task declared in the package | The installer build uses a registry Run key instead, which a package can't |
| Updates | Delivered by the Store | The GitHub updater is switched off in the Store version, so it makes no network requests at all |
| Where data lives | Still `%LOCALAPPDATA%\FontA` as far as FontA is concerned; Windows keeps it in a private per-app copy and removes it when the app is uninstalled | Standard packaged-app behaviour |

The code decides this at run time (`PackageIdentity.IsPackaged`), so the GitHub installer build behaves exactly as before.

## One-time setup (you, about 20 minutes, free)

1. **Create an individual developer account** at <https://storedeveloper.microsoft.com>. It is free for individuals. Choose
   *Individual*, and choose **South Africa** if it is offered in the country list (the country cannot be changed later).
   You will verify your email and identity.
2. In **Partner Center**, open *Apps and games* > *New product* > *MSIX or PWA app*, type the name **FontA**, and press
   *Reserve product name*. If "FontA" is taken, try "FontA Font Manager".
3. Open the product, then *Product management* > *Product identity*. Copy three values:
   - **Package/Identity/Name** (looks like `12345GusRabo.FontA`)
   - **Package/Identity/Publisher** (looks like `CN=ABCD1234-...`)
   - **Package/Properties/PublisherDisplayName** (the publisher name shown to customers)

   These are not secrets; they are printed inside every published package.

## Building the package

```powershell
.\scripts\build-store-package.ps1 -Version 0.1.14 `
    -IdentityName "<Package/Identity/Name>" `
    -Publisher "<Package/Identity/Publisher>" `
    -PublisherDisplayName "<PublisherDisplayName>"
```

The result is `artifacts\store\FontA_0.1.14_x64.msix`. Each Store submission needs a higher version than the last, and the
fourth number must be `0` (the script adds it).

## The submission (Partner Center)

Work through the tabs of the submission:

- **Pricing and availability:** Free, all markets.
- **Properties:** category *Productivity* (or *Photo & video* / *Design*), and the system requirements Windows 10 1809 or later, 64-bit.
- **Age ratings:** answer the questionnaire honestly (no violence, no user-generated content, no purchases, no sharing).
- **Packages:** upload `FontA_<version>_x64.msix`.
- **Store listing:** use the text below; add the screenshots (`assets/fonta-app-hd.png` is a good first one), and the logo `assets/fonta-icon.png`.
  Put `https://github.com/GusRabo/FontA/blob/main/PRIVACY.md` in the privacy policy field.
- **Notes for certification:** use the text below. FontA asks for the `runFullTrust` capability, which Microsoft reviews.

### Store listing text

**Short description:** A fast, native Windows font manager. Browse, preview and activate fonts without installing them.

**Description:**

> FontA is a free, open-source font manager for Windows. Point it at your folders of fonts and it builds a searchable
> library. Preview every font with your own sample text, organise fonts with favorites, tags and collections, and switch
> fonts on for the current Windows session only, so they never need to be installed.
>
> An optional feature reads your Illustrator, InDesign, Photoshop, After Effects and PDF files to find out which fonts
> you actually use, so unused fonts can be switched off automatically.
>
> FontA runs entirely on your PC. It has no accounts, no ads and no telemetry, and your font files are never modified.
> The source code is on GitHub under the GPL-3.0 licence.

**Keywords:** font manager, fonts, typography, font viewer, font preview, designer, activate fonts

### Notes for certification

> FontA is a desktop font manager. It declares `runFullTrust` because it (1) activates font files for the current
> Windows session with the GDI `AddFontResourceEx` API so that other applications can use them, (2) reads font files and
> design documents from folders the user chooses anywhere on the PC, including external and network drives, and (3) draws
> a notification-area icon. It needs no administrator rights, makes no network requests, and collects no data. Source:
> https://github.com/GusRabo/FontA. To test: add a folder of fonts with "Add folder", then click the circle beside a
> font to activate it; it then appears in other apps' font lists until FontA is closed.

## After the first submission is certified

- Releases on GitHub (the installer) and in the Store can run side by side. A person should use one or the other, not
  both: the two copies would fight over the same library folder.
- For each new version: bump the version, build the package with the script, upload it as a new submission.
- Update the README and `CODE_SIGNING.md` to mention the Store as an install route once it is live.
