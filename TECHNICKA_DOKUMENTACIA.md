# Technická dokumentácia

## Prehľad

Pokladničný prehľad je desktopová aplikácia Windows postavená na WPF a .NET 10. Volá EMSystem API, vytvára prehľad dokladov a lokálne exportuje Excel a PDF. Nepoužíva vlastný server ani databázu.

## Požiadavky a spustenie zo zdrojového kódu

- Windows s .NET 10 SDK.
- Prístupový token EMSystemu s oprávneniami `COMPANY_READ`, `POS_READ` a `RETAIL_JOURNAL_READ`.
- Pripojenie na internet a dostupnosť EMSystemu.

V koreňovom priečinku projektu:

```powershell
dotnet restore PosFilter.csproj
dotnet run --project PosFilter.csproj -c Release
```

Testy sú samostatná konzolová aplikácia, nie projekt testovacieho frameworku:

```powershell
dotnet run --project Tests\PosFilter.Tests.csproj -c Release
```

Testy používajú simulované odpovede API a zahŕňajú spracovanie dokladov, súčty, WPF ovládacie prvky a exporty.

## Štruktúra

| Súbor | Zodpovednosť |
| --- | --- |
| `MainWindow.xaml`, `MainWindow.xaml.cs` | Rozhranie, ovládanie načítania a exportu, zobrazovanie chýb. |
| `EmSystemClient.cs` | HTTP komunikácia, stránkovanie a konverzia časového intervalu. |
| `Report.cs`, `ReportTotals.cs` | Výber dokladov, klasifikácia úhrad a súčty. |
| `ReportExport.cs`, `PdfTableWriter.cs` | Exporty XLSX a PDF. |
| `TokenStore.cs` | Lokálne uloženie a odstránenie tokenu. |
| `UpdateClient.cs`, `UpdateInstaller.cs` | Kontrola a overenie vydania, príprava a inštalácia aktualizácie. |
| `Assets` | Ikona, obrázky a voliteľný skript na ich vytvorenie. |
| `Tests\Program.cs` | Funkčné testy spúšťané ako konzolový program. |

Exporty používajú balíky ClosedXML a PDFsharp; presné verzie závislostí sú v `PosFilter.csproj`. PDF používa písma Arial z Windows. Skript na regenerovanie obrázkov vyžaduje Python, Pillow a písma Segoe UI z Windows; na bežné zostavenie sa nespúšťa.

## Integrácia a spracovanie

Klient sa pripája cez HTTPS na `https://emsystem.pc3000.sk/` s Bearer tokenom. Používa `api/v2/companies`, `api/pos` a `api/retail-journal/receipts`. Presmerovania sú vypnuté a časový limit požiadavky je 60 sekúnd.

Interval zahŕňa oba dni zadané používateľom: začiatok prvého dňa a začiatok nasledujúceho dňa sa prepočítajú zo slovenského časového pásma na Unix čas. Odpovede dokladov sa načítavajú po stránkach až po prázdnu stránku; opakované ID vyvolá chybu, pretože žurnál sa mohol počas načítania zmeniť.

Ak je vybrané jedno predajné miesto, požiadavky obsahujú jeho `posId`, takže filtrovanie môže vykonať priamo EMSystem. Pri viacerých miestach sa zachová jedna stránkovaná požiadavka za spoločnosť; výber sa v oboch prípadoch opätovne overuje pri zostavení prehľadu.

Spracovanie ponechá vybrané predajné miesta a doklady s položkami vrátane záporných hodnôt. Úhrady sa sumarizujú raz za doklad, podľa predajného miesta a meny. Doklady s viacerými nenulovými spôsobmi úhrady sú zmiešané; úhrady sa nerozpočítavajú na položky.

Prehľad položiek zoskupuje záznamy podľa predajného miesta, názvu, PLU, presnej jednotkovej ceny a meny. Dátum a doklad nie sú súčasťou kľúča. Najprv sa použije prípadný filter platby, potom sa sčítajú množstvá a sumy. Hodnoty bez DPH a s DPH sa pred sčítaním zaokrúhlia za každý pôvodný riadok na dve desatinné miesta, rovnako ako pôvodné súčty v hlavičkách. Súhrny úhrad a dokladov zostávajú nezmenené. Excel a PDF obsahujú súhrn všetkých položiek aj skupiny podľa úhrady, nezávisle od filtra v rozhraní; celkový súhrn a skupiny sa nesmú sčítať navzájom.

## Token a citlivé údaje

Token sa ukladá do `%LOCALAPPDATA%\PosFilter\token.dat` pomocou Windows DPAPI s rozsahom aktuálneho používateľa. Je viazaný na dané konto a počítač. Nepridávajte tokeny, exporty ani reálne údaje zákazníkov do repozitára alebo vydania. Súbor `.gitignore` pomáha vylúčiť bežné lokálne a generované súbory, ale nenahrádza kontrolu obsahu pred commitom.

## Aktualizácie

Po spustení a na požiadanie klient kontroluje najnovšie verejné GitHub vydanie cez HTTPS. GitHub token ani token EMSystemu sa pri kontrole neposiela. Podporované sú stabilné tagy `vMAJOR.MINOR.PATCH`; ponúkne sa len vyššia verzia, než je verzia zostavenej aplikácie. Odložená aktualizácia zostáva označená v okne.

Po súhlase používateľa sa stiahne presne pomenovaný ZIP z vydania, overí sa jeho veľkosť a SHA-256 podľa GitHub API a povolený obsah sa rozbalí do dočasného priečinka. Po ďalšom potvrdení pomocná kópia aktuálnej aplikácie počká na jej ukončenie, zazálohuje pôvodné súbory, nahradí ich a spustí novú verziu. Pri chybe výmeny sa pokúsi súbory obnoviť; prípadná chyba obnovy zobrazí umiestnenie zálohy. Iné súbory v priečinku aplikácie, token a exporty sa nemenia.

Kontrolný súčet overuje zhodu so súborom publikovaným na GitHube, nie nezávislý digitálny podpis vydavateľa. Dôvera preto závisí od zabezpečenia účtu a repozitára GitHub. Automatická aktualizácia vyžaduje verejný repozitár, internet a právo zapisovať do priečinka aplikácie. Zmeny zdrojového kódu sa používateľom doručia až vytvorením nového vydania.

## Zostavenie prenosného vydania

Verzia aplikácie je v `PosFilter.csproj`. Pre 64-bitový Windows vytvorte samostatné zostavenie s externými natívnymi knižnicami:

```powershell
dotnet publish PosFilter.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=false -o publish-fast-1.4.1
```

Zabaľte výsledný EXE a päť natívnych DLL uvedených v `UpdateClient.PackageFiles` priamo do koreňa ZIP archívu; nepridávajte PDB ani ďalšie súbory. Aktualizátor kontroluje presný zoznam súborov. Pri zmene výstupu SDK treba tento zoznam a testy upraviť. Výsledok obsahuje potrebný .NET runtime. Po otestovaní pripojte ZIP pomenovaný `PokladnicnyPrehlad-<verzia>-win-x64.zip` ku GitHub release s tagom `v<verzia>`, zodpovedajúcim verzii projektu, a označte ho ako najnovšie vydanie. GitHub musí sprístupniť aj SHA-256 súboru v API. Nevkladajte do archívu tokeny ani exporty.

Alternatívne možno použiť `-p:IncludeNativeLibrariesForSelfExtract=true` a vytvoriť samostatný EXE; pri prvom spustení sa jeho natívne súčasti rozbaľujú.
