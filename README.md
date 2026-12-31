# dota2_overlay

Un overlay pentru modul Midway of Madness din Dota 2: arată peste joc suvenirurile, augmentele, itemele și antichitățile
pentru toți cei 31 de eroi ai evenimentului. Când se deschide shop-ul sau o alegere de recompensă, arată doar ce e în ofertă
și are eroul în tabelă. În luptă nu se vede nimic.

E o fereastră Windows obișnuită, transparentă, prin care trec clickurile. Nu citește memoria jocului și nu modifică nimic în el.
Iconițele itemelor le citește din fișierele Dota instalate pe calculator; în repo nu e nicio imagine din joc.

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
| `Ctrl+F1` / `Ctrl+F2` / `Ctrl+F3` / `Ctrl+F4` | Legion / Lina / Kunkka / Crystal Maiden: arată tabela eroului sau, în shop, schimbă panoul |
| `Ctrl+Shift+F1` / `F2` / `F3` / `F4` / `F5` | Gyrocopter / Hoodwink / Dark Seer / Timbersaw / Venomancer, la fel |
| `Ctrl+F10` / `Ctrl+Shift+F10` | eroul următor / eroul dinainte: ceilalți 22 de eroi nu au tasta lor |
| `Ctrl+F6` | arată sau ascunde tabela întreagă |
| `Ctrl+F7` | mută în stânga sau în dreapta |
| `Ctrl+F8` | schimbă mărimea |
| `Ctrl+F9` | pornește sau oprește citirea shop-ului |
| `Ctrl+F11` | închide |

Cât timp rulează overlay-ul, tastele acestea nu mai ajung la alte programe. O tastă ținută deja de alt program apare cu roșu.

O tabelă prea înaltă e micșorată cât să încapă: în stânga până deasupra minimap-ului (70% din înălțimea ecranului), iar în
dreapta, unde jocul are mai puțin jos, până la 84%.

## Build-ul pe scurt

Sub descrierea eroului, în capul tabelei, și în panoul din shop e scris unde duce build-ul:

- **Build final**: cele 6 iteme cu care se termină run-ul, cu iconițele lor. Sunt primele locuri din tabela eroului, cu
  itemele și antichitățile la un loc, deci cele care apar cel mai des în build-urile câștigătoare. Dintre două iteme făcute
  unul din celălalt rămâne doar primul. Ce se consumă la cumpărare (lista `consumed` din `config.json`) nu ocupă un loc și
  e scris dedesubt. Dacă jocul trimite inventarul, un item pe care îl ai e verde, cu bifă.
- **Augmente, în ordine** (doar în panou, fiindcă în tabelă sunt chiar dedesubt): primele 4 augmente din tabelă, cu momentul
  lor și cu efectul de căutat, cum îl scrie jocul.

- **Cizmele alese**: un erou cu `boots` în `config.json` are mereu acele cizme între cele 6, chiar dacă locul lor din tabelă
  e mai departe; atunci iau ultimul loc.
- **Build ales de mână**: un erou cu `final` în `config.json` are ca build final chiar acele iteme, în ordinea scrisă, și tot
  ele au primele locuri din tabelă și din shop, înaintea celor numărate din surse. Cizmele alese nu mai intră peste ele.
  Așa e Gyrocopter: Daedalus, Black King Bar, Octarine Core, Dragon Lance, Butterfly, Spell Prism. Rândurile fără procent
  din surse au eticheta „Ales”.

Cele 6 iteme sunt cele mai des întâlnite, nu un build verificat ca întreg: la eroii fără cizme alese pot fi printre ele două
perechi de cizme, deși viteza lor nu se adună.

### Din ce se fac antichitățile

În tabela întreagă, sub fiecare antichitate e poza ei și, lângă ea, piesele din care se face, fiecare cu iconița ei, și
rețeta cu aurul ei. O piesă care există doar în eveniment (de exemplu Quickening Charm) are dedesubt un rând al ei, cu `↳`,
cu piesele ei. Antichitățile care sunt doar în linia „Ordine” sunt la sfârșitul secțiunii, cu numele scris.
Rețetele și aurul lor sunt din fișierele jocului (`npc_items_custom.txt` al evenimentului).

## Alegerea eroului

Overlay-ul citește numele eroului din bara de jos a jocului și trece singur pe tabela lui, dacă o are. Numele
trebuie citit la fel de două ori la rând.

- O tastă de erou are întâietate: tabela aleasă cu ea rămâne până când în bara de jos apare alt erou.
- Dacă selectezi un coechipier, bara arată eroul lui, deci și overlay-ul. Revine când îți selectezi eroul.
- Pentru un erou fără tabelă rămâne ultima tabelă, iar verdictele nu sunt pentru el.

## Citirea shop-ului

Cât timp Dota 2 e în față, overlay-ul face o dată pe secundă o poză a mijlocului ecranului și citește numele scrise acolo, cu
cititorul de text din Windows. Poza nu se salvează și nu pleacă de pe calculator.

- Jocul trebuie să fie în engleză, iar Windows să aibă instalată limba engleză.
- Cu shop-ul deschis, poza e a întregii lățimi a ecranului și se face de trei ori pe secundă: shop-ul mărit din eveniment, cu
  patru coloane de iteme, ajunge aproape de margini.
- Panoul din dreapta se îngustează cât să încapă lângă shop. Lângă un shop și mai lat nu scade sub o zecime din lățimea
  ecranului, ca să rămână de citit, așa că poate acoperi marginea ultimei coloane.

În shop sunt marcate doar două lucruri: augmentele și ce ține de primele 3 iteme din tabela eroului, adică itemele
acelea și componentele lor. Restul shop-ului rămâne fără etichete. Dacă jocul trimite inventarul, un item pe care îl ai deja
iese din cele 3 și îi ia locul următorul din tabelă. Câte iteme contează se schimbă din `config.json`, la `top`.

Numărul de pe etichetă e locul itemului între toate itemele și antichitățile din tabela eroului și e scris și în tabelă, în
fața numelui. Locul urmează tabela: întâi după procentul din ea (în câte build-uri câștigătoare apare itemul), cu itemele și
antichitățile la un loc, apoi cele fără procent („Târziu” sau doar în linia „Ordine”), cum sunt scrise. Win rate-ul nu
schimbă locul, e doar scris sub verdict. La o componentă e locul itemului mare în care intră. Dacă intră în mai multe dintre
primele 3, eticheta e pentru cel mai bun dintre ele, chiar dacă nu e cel din capul coloanei.

| Etichetă | Ce înseamnă |
|---|---|
| **2** DA, verde | itemul e al doilea în tabela eroului |
| **3** → Scepter, verde | componenta intră în Aghanim's Scepter, care e al treilea |
| ✓ DA, verde, fără număr | augment cu efectul din tabelă |

La Augments e mereu un verdict: DA, POATE sau NU. Un augment prins sub o componentă are etichetă doar când e bun. La
același loc, în panou e întâi ce are nevoie de mai puțini pași.

Verdictul unui item e lângă poza lui, în capul coloanei, și ține loc și pentru componentele lui. O componentă din altă
coloană are eticheta ei, lângă preț, când intră într-un item din tabelă, direct sau prin alt item. De exemplu, Buckler intră
în Vladmir's Offering, iar acesta în Ristul's Devotion. Drumul întreg e scris în panoul din dreapta. Componentele cumpărate
deja nu intră în top. Lângă numele itemului mare e și iconița lui. Dacă fișierele jocului nu se pot citi, rămâne doar textul.

La recompense, unde se alege una singură, fiecare are verdictul ei: DA, POATE (depinde de suvenirurile tale) sau NU (gri: nu
e în tabelă, roșu: de evitat). Un suvenir cu DA are și locul lui: al câtelea e între suvenirurile bune din tabela eroului, nu
între cele trei oferite. Nu ține cont de cât de târziu e în run.
Sub fiecare recompensă jocul scrie ce pierzi dacă o iei, de exemplu „Lose 6 Strength”. Panoul arată asta la fiecare. Dacă e
ceva de care eroul are nevoie (lista `hurts` din `config.json`, aleasă după atributul și felul eroului), e scris și pe etichetă,
iar recompensa trece după cele de același nivel care nu costă așa ceva. Ce suveniruri ai deja, overlay-ul nu știe.

Sub verdict e win rate-ul eroului cu itemul acela sau, la o componentă, cu itemul mare în care intră. E din run-uri de peste
30 de minute, deci se compară cu media eroului din capul panoului, nu cu 50%. Itemele scumpe par mai bune decât sunt, pentru
că echipele care câștigă au și mai mult aur. Lipsește la itemele cu sub 100 de run-uri, la suveniruri și la augmente, unde
sursa nu dă cifre. Cifrele sunt în `config.json`, la `winRates` și `average`, luate pe 22 decembrie 2026 de pe
[dotacounterpick.com](https://dotacounterpick.com/midway-of-madness/kunkka).

Rețetele sunt în `config.json`, la `recipes`, luate din [dotaconstants](https://github.com/odota/dotaconstants) în decembrie 2026, iar cele ale antichităților de pe [dotacounterpick.com](https://dotacounterpick.com/midway-of-madness/antiques). `short` e numele de pe etichetă. Dacă adaugi un item în tabelă, adaugă-i și rețeta.

- Nu vede inventarul: arată și itemele pe care le ai deja. Doar componentele cu „OWNED” în shop sunt sărite.
- În shop, numele unui suvenir e pe un augment **pentru** el, care ajută doar dacă ai suvenirul.
- Un augment e verde doar dacă efectul lui e cel din tabelă. Altfel e doar în panou, cu alb și cu efectul scris dedesubt.

Dacă scapă un nume, un screenshot al jocului se poate verifica așa:

```powershell
.\app\Dota2Overlay.exe --check C:\cale\captura.png Kunkka | Out-Host
```

Cu încă o cale la sfârșit, de exemplu `C:\cale\verdicte.png`, salvează acolo captura cu etichetele pe ea.

Tabela întreagă a unui erou se poate salva ca imagine, fără joc și fără să atingă overlay-ul care rulează:

```powershell
.\app\Dota2Overlay.exe --table Kunkka C:\cale\tabela.png | Out-Host
```

### Aur și inventar

Aurul e citit din shop, de lângă butonul Re-roll, iar prețurile de lângă fiecare item. În top e întâi ce îți permiți acum.
Ce e prea scump vine după, cu eticheta palidă, iar în panou scrie cât aur îți lipsește. Dacă un item întreg e prea scump,
apar în schimb piesele lui pe care ți le permiți. Un preț care nu s-a putut citi nu scoate nimic din top.

Ce ai deja în inventar se poate afla doar de la joc, prin Game State Integration, funcția oficială prin care Dota trimite
date unui program de pe același calculator. Overlay-ul doar le primește, pe `127.0.0.1`, portul `gamePort` din `config.json`.
Ca să meargă:

1. Pune fișierul `gamestate_integration_dota2overlay.cfg` în folderul jocului, la `game\dota\cfg\gamestate_integration\`,
   cu conținutul de mai jos.
2. În Steam, la Dota 2 → Properties → Launch Options, adaugă `-gamestateintegration`.
3. Repornește Dota.

```
"Dota2Overlay"
{
    "uri"       "http://127.0.0.1:53570/"
    "timeout"   "5.0"
    "buffer"    "0.5"
    "throttle"  "0.5"
    "heartbeat" "10.0"
    "data"
    {
        "player"    "1"
        "hero"      "1"
        "items"     "1"
    }
}
```

Când datele vin, itemele din tabelă pe care le ai deja nu mai apar în top, și nici piesele pentru ele. În josul tabelei scrie
„inventar din joc: vine” sau „nu vine”. Fără pașii de mai sus totul merge ca înainte, doar că overlay-ul nu știe ce ai.

## Schimbarea datelor

Eroii, tabelele și tastele sunt în `config.json`. După o schimbare, se rulează din nou `dotnet publish`.
Un rând e `["nume", "etichetă", "detaliu"]`, iar o etichetă care începe cu `+` e verde și una cu `-` e roșie.
Dacă jocul scrie altfel numele, al patrulea element spune cum: `"Old Pebble|Unicycle"` caută oricare dintre cele două.
`inGame` spune cum scrie jocul numele unui erou, dacă diferă de `name`.

`hotkey` poate lipsi: eroul e atunci ales singur, după bara de jos, sau cu tastele `next` și `previous`.
La `recipes`, un item care se cumpără întreg are `parts` gol: e acolo doar pentru numele scurt și pentru iconiță. `icon` e numele
pozei din fișierele jocului; la un item al evenimentului are în față folderul lui, ca în
`dark_carnival_game_mode/vermillion_robe`.
La un item pe care îl are doar evenimentul, `scroll` e aurul rețetei lui (0 dacă nu are rețetă). `made` spune felurile de
a-l face care se arată, fiecare cu piesele lui, când nu sunt pur și simplu toate cele din `parts`: unul din mai multe
(Trident), aceeași piesă de două ori (Vambrace) sau o piesă de un anumit nivel (`Dagon 5`). Fiecare piesă arătată are nevoie
de `icon` la `recipes`.
`idea` e descrierea scurtă a build-ului, scrisă în capul tabelei: ce abilitate spamezi și ce urmărește build-ul.
`hurts` spune ce nu vrea eroul să piardă, cum scrie jocul sub o recompensă: `["Strength", "All stats"]`.
La augmente, al cincilea spune ce efect e cel bun, cu numele întreg, cum îl scrie jocul: `"Width|Stun duration"`. Un augment al
aceleiași abilități cu alt efect, de exemplu `Damage` sau `Cooldown`, nu primește „DA”, iar panoul scrie care e efectul bun.

## Cât costă și pe ce ecrane merge

O citire durează cam 130 ms și folosește cam 150 ms de procesor (măsurat pe un ecran 4K). În luptă se citește o dată pe
secundă, adică în jur de 15% dintr-un singur nucleu, iar cu shop-ul deschis de trei ori pe secundă, în jur de 50% dintr-un
nucleu. Efectul asupra FPS-ului din joc nu a fost măsurat.

Locurile etichetelor sunt socotite din înălțimea ferestrei jocului. Aceleași shop-uri, micșorate la 1440p și la 1080p, dau
aceleași verdicte și aceleași locuri ca la mărimea lor; la 1080p cititorul mai scapă câte o valoare mică, de exemplu „-4%”.
Pe ecrane care nu sunt 16:9 nu a fost încercat.

## Teste

```powershell
dotnet test tests
```

Testele rulează pe ce s-a citit din shop-uri și alegeri de recompense reale, păstrat ca text în `tests\Shops` (fiecare rând e un
text, locul lui și cât de luminos e), fără nicio imagine din joc. Nu au nevoie de Dota și nu depind de win rate-uri.

## Actualizarea win rate-urilor

Cifrele din `config.json` sunt cele din ziua scrisă la `winRatesFrom`, care apare și în josul tabelei. Se aduc la zi cu:

```powershell
.\app\Dota2Overlay.exe --update | Out-Host
```

Comanda descarcă cifrele publice de pe dotacounterpick.com și rescrie doar liniile `average` și `winRates` ale fiecărui erou din
`app\config.json`. Cu o cale la sfârșit rescrie alt fișier, de exemplu `config.json` din repo. Restul fișierului rămâne cum
era. Overlay-ul pornit le arată după o repornire. Doar comanda asta folosește internetul: overlay-ul însuși nu trimite și nu
descarcă nimic.

## De unde vin datele

De pe site-uri făcute de fani, citite în 20–22 decembrie 2026, nu de la Valve: [midwaybuilds.me](https://midwaybuilds.me),
[dotacounterpick.com](https://dotacounterpick.com/midway-of-madness/kunkka), [shrinecodex.com](https://shrinecodex.com),
[skycoach.gg](https://skycoach.gg/blog/dota-2/articles/midway-of-madness-guide) și un ghid de pe Steam.
Procentul de lângă un item arată în câte build-uri câștigătoare apare, nu șansa de câștig.
Numele itemelor, rețetele antichităților și numele și valorile efectelor de la augmente sunt verificate cu fișierele modului
din jocul instalat (`game\dota_addons\dark_carnival`), unde diferă de site-uri.

Tabelele celor 22 de eroi adăugați pe 27 decembrie 2026 sunt făcute după aceeași regulă pentru toți, din aceleași site-uri:

- suvenirurile: cele mai bune la start și mai târziu de pe dotacounterpick, plus cele mai folosite de pe midwaybuilds;
- augmentele: abilitățile care fac cel puțin 10% din damage-ul eroului sunt „Devreme”, apoi cele pe care jucătorii au cel mai
  des augmente (shrinecodex, din replay-uri); numele și valorile efectelor sunt din fișierele jocului;
- ordinea abilităților: cea de pe dotacounterpick unde există, altfel cea mai aleasă la fiecare nivel (shrinecodex);
- itemele și antichitățile: cele mai folosite în build-urile câștigătoare (midwaybuilds).

Descrierile în română și `idea` sunt scrise de mână după aceste date, iar `hurts` după atributul și felul eroului.
