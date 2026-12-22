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
| `Assets` | Ikona, obrázky a voliteľný skript na ich vytvorenie. |
| `Tests\Program.cs` | Funkčné testy spúšťané ako konzolový program. |

Exporty používajú balíky ClosedXML a PDFsharp; presné verzie závislostí sú v `PosFilter.csproj`. PDF používa písma Arial z Windows. Skript na regenerovanie obrázkov vyžaduje Python, Pillow a písma Segoe UI z Windows; na bežné zostavenie sa nespúšťa.

## Integrácia a spracovanie

Klient sa pripája cez HTTPS na `https://emsystem.pc3000.sk/` s Bearer tokenom. Používa `api/v2/companies`, `api/pos` a `api/retail-journal/receipts`. Presmerovania sú vypnuté a časový limit požiadavky je 60 sekúnd.

Interval zahŕňa oba dni zadané používateľom: začiatok prvého dňa a začiatok nasledujúceho dňa sa prepočítajú zo slovenského časového pásma na Unix čas. Odpovede dokladov sa načítavajú po stránkach až po prázdnu stránku; opakované ID vyvolá chybu, pretože žurnál sa mohol počas načítania zmeniť.

Spracovanie ponechá vybrané predajné miesta a doklady s položkami vrátane záporných hodnôt. Úhrady sa sumarizujú raz za doklad, podľa predajného miesta a meny. Doklady s viacerými nenulovými spôsobmi úhrady sú zmiešané; úhrady sa nerozpočítavajú na položky. Súčty v hlavičkách a súhrny PDF vychádzajú z hodnôt zaokrúhlených na dve desatinné miesta pre každý riadok. Export obsahuje všetky skupiny, nezávisle od filtra v rozhraní.

## Token a citlivé údaje

Token sa ukladá do `%LOCALAPPDATA%\PosFilter\token.dat` pomocou Windows DPAPI s rozsahom aktuálneho používateľa. Je viazaný na dané konto a počítač. Nepridávajte tokeny, exporty ani reálne údaje zákazníkov do repozitára alebo vydania. Súbor `.gitignore` pomáha vylúčiť bežné lokálne a generované súbory, ale nenahrádza kontrolu obsahu pred commitom.

## Zostavenie prenosného vydania

Verzia aplikácie je v `PosFilter.csproj`. Pre 64-bitový Windows vytvorte samostatné zostavenie s externými natívnymi knižnicami:

```powershell
dotnet publish PosFilter.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=false -o publish-fast-1.3.0
```

Zabaľte výsledný EXE a všetky DLL z výstupného priečinka do ZIP archívu; súbor PDB nie je potrebný na spustenie. Výsledok obsahuje potrebný .NET runtime. Po otestovaní pripojte ZIP ku GitHub release s tagom zodpovedajúcim verzii projektu. Nevkladajte do archívu tokeny ani exporty.

Alternatívne možno použiť `-p:IncludeNativeLibrariesForSelfExtract=true` a vytvoriť samostatný EXE; pri prvom spustení sa jeho natívne súčasti rozbaľujú.
