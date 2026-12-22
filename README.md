# Pokladničný prehľad

Jednoduchý prehľad pokladničných dokladov a úhrad z EMSystemu pre Windows. Výsledky môžete prezerať a uložiť do Excelu alebo PDF.

## Stiahnutie a spustenie

1. Na stránke [Releases](https://github.com/maykSVK/PokladnicnyDoklad/releases/latest) stiahnite najnovší súbor `PokladnicnyPrehlad-...-win-x64.zip`.
2. ZIP rozbaľte do priečinka podľa vlastného výberu.
3. V rozbalenom priečinku spustite `PokladnicnyPrehlad.exe`. Ostatné súbory ponechajte vedľa neho.

Aplikácia je určená pre 64-bitový Windows a nevyžaduje inštaláciu. Na načítanie údajov potrebujete pripojenie na internet a vlastný prístupový token EMSystemu s oprávnením čítať spoločnosti, predajné miesta a fiškálny žurnál.

## Ako vytvoriť prehľad

1. Kliknite na **Nastavenia tokenu**, vložte svoj prístupový token a kliknite na **Uložiť**. Token nikomu neposielajte.
2. Kliknite na **Načítať spoločnosti** a vyberte spoločnosť.
3. Vyberte aspoň jedno predajné miesto. Viac miest označíte pomocou **Ctrl + kliknutie**.
4. Nastavte dátum od a dátum do. Do prehľadu sa zahrnú oba vybrané dni.
5. Kliknite na **Zobraziť doklady**. Prebiehajúce načítanie môžete zrušiť tlačidlom **Zrušiť načítanie**.
6. Výsledky si prezrite na záložkách **Položky dokladov**, **Súhrn úhrad** a **Doklady a úhrady**.
7. Ak chcete výsledky uložiť, kliknite na **Exportovať Excel** alebo **Exportovať PDF** a vyberte umiestnenie súboru.

Po zmene spoločnosti, predajného miesta alebo dátumu načítajte výsledky znova. Token môžete v nastaveniach nahradiť alebo odstrániť. Je uložený chránený pre vaše konto Windows na danom počítači; na inom počítači alebo konte ho zadajte znova.

## Aktualizácie

Pri spustení aplikácia cez internet skontroluje nové vydanie. Keď ho nájde, ponúkne okamžité stiahnutie alebo možnosť **Neskôr**. Upozornenie a tlačidlo na stiahnutie zostanú hore v okne. Aktualizácie môžete skontrolovať aj tlačidlom **Skontrolovať aktualizácie**.

Po stiahnutí sa aplikácia opýta na inštaláciu. Pred jej potvrdením ukončite ostatné otvorené kópie aplikácie a uložte si rozpracovanú prácu. Aplikácia sa potom reštartuje. Aktualizácia potrebuje právo zapisovať do priečinka aplikácie; token a uložené exporty nemení. Ak kontrola alebo aktualizácia zlyhá, aplikácia zobrazí chybu a môžete ju skúsiť znova.

## Ako čítať výsledky

- Na záložke **Položky dokladov** sú rovnaké položky s rovnakou jednotkovou cenou za celé vybrané obdobie zlúčené do jedného riadku. Predajné miesta a meny zostávajú oddelené. Množstvá a hodnoty sa sčítajú vrátane vrátení; položky s odlišným názvom alebo PLU sa nezlučujú.
- Položky môžete filtrovať podľa spôsobu úhrady. Pri voľbe **Všetky** sa zlučujú aj položky z dokladov s rôznym spôsobom platby. Pri výbere úhrady sa najprv použije filter a až potom zlučovanie. Zmiešané úhrady zostávajú v samostatnej skupine.
- **Súhrn úhrad** a **Doklady a úhrady** zahŕňajú všetky načítané doklady bez ohľadu na filter položiek. Každý doklad sa do súhrnu započíta len raz.
- Súčty v hlavičkách zahŕňajú všetky načítané riadky daného pohľadu a meny uvádzajú oddelene.
- Excel aj PDF obsahujú zoskupené položky za všetky úhrady aj samostatne podľa skupín, bez ohľadu na vybraný filter. Celkový prehľad a jednotlivé skupiny zobrazujú tie isté údaje, preto ich súčty navzájom nepripočítavajte.
- Zahrnuté sú len doklady s položkami vrátane vrátení. Doklady bez položiek, napríklad niektoré výbery, sa nezapočítavajú.
- Údaje poskytuje EMSystem. Pred použitím na účtovné účely si výsledky skontrolujte.

## Ak nastane problém

- **Prístup bol odmietnutý:** skontrolujte platnosť tokenu a jeho oprávnenia. V prípade potreby požiadajte správcu EMSystemu o pomoc.
- **Údaje sa nenačítali:** overte internetové pripojenie a skúste načítanie zopakovať.
- **Chýbajú doklady:** overte spoločnosť, vybrané predajné miesta a obdobie. Doklady bez položiek sa nezobrazujú. Ak sa žurnál počas načítania menil, načítanie zopakujte.

Technické informácie pre vývojárov sú v [technickej dokumentácii](TECHNICKA_DOKUMENTACIA.md).
