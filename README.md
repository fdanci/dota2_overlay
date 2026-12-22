# dota2_overlay

Un overlay pentru modul Midway of Madness din Dota 2: arată peste joc suvenirurile, augmentele, itemele și antichitățile
pentru Legion Commander, Lina și Kunkka.

E o fereastră Windows obișnuită, transparentă, prin care trec clickurile. Nu citește memoria jocului și nu modifică nimic în el.

## Pornire

Cere .NET 10 SDK, pe Windows.

```powershell
dotnet publish -c Release -o app
.\app\Dota2Overlay.exe
```

În Dota 2, la Settings → Video, modul de afișare trebuie să fie **Borderless Window**. În fullscreen exclusiv, overlay-ul nu se vede.

## Taste

| Tastă | Ce face |
|---|---|
| `Ctrl+F1` / `Ctrl+F2` / `Ctrl+F3` | Legion / Lina / Kunkka |
| `Ctrl+F6` | ascunde sau arată |
| `Ctrl+F7` | mută în stânga sau în dreapta |
| `Ctrl+F8` | schimbă mărimea |
| `Ctrl+F11` | închide |

Cât timp rulează overlay-ul, tastele acestea nu mai ajung la alte programe. O tastă ținută deja de alt program apare cu roșu.

## Schimbarea datelor

Eroii, tabelele și tastele sunt în `config.json`. După o schimbare, se rulează din nou `dotnet publish`.
Un rând e `["nume", "etichetă", "detaliu"]`, iar o etichetă care începe cu `+` e verde și una cu `-` e roșie.

## De unde vin datele

De pe site-uri făcute de fani, citite în 20–22 decembrie 2026, nu de la Valve: [midwaybuilds.me](https://midwaybuilds.me),
[dotacounterpick.com](https://dotacounterpick.com/midway-of-madness/kunkka), [shrinecodex.com](https://shrinecodex.com),
[skycoach.gg](https://skycoach.gg/blog/dota-2/articles/midway-of-madness-guide) și un ghid de pe Steam.
Procentul de lângă un item arată în câte build-uri câștigătoare apare, nu șansa de câștig.
