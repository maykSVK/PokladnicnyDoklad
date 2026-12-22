# Pokladničný prehľad

Jednoduchý prehľad pokladničných dokladov a úhrad z EMSystemu pre Windows. Výsledky môžete prezerať a uložiť do Excelu alebo PDF.

## Stiahnutie a spustenie

1. Na stránke [Releases](https://github.com/maykSVK/PokladnicnyDoklad/releases/latest) stiahnite súbor `PokladnicnyPrehlad-1.3.0-win-x64.zip`.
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

## Ako čítať výsledky

- Na záložke **Položky dokladov** môžete výsledky filtrovať podľa spôsobu úhrady. Zmiešané úhrady zostávajú v samostatnej skupine.
- **Súhrn úhrad** a **Doklady a úhrady** zahŕňajú všetky načítané doklady bez ohľadu na filter položiek. Každý doklad sa do súhrnu započíta len raz.
- Súčty v hlavičkách zahŕňajú všetky načítané riadky daného pohľadu a meny uvádzajú oddelene.
- Excel aj PDF obsahujú všetky skupiny úhrad bez ohľadu na vybraný filter. V Exceli je celkový list položiek aj samostatný list pre každú skupinu; ich súčty preto navzájom nepripočítavajte.
- Zahrnuté sú len doklady s položkami vrátane vrátení. Doklady bez položiek, napríklad niektoré výbery, sa nezapočítavajú.
- Údaje poskytuje EMSystem. Pred použitím na účtovné účely si výsledky skontrolujte.

## Ak nastane problém

- **Prístup bol odmietnutý:** skontrolujte platnosť tokenu a jeho oprávnenia. V prípade potreby požiadajte správcu EMSystemu o pomoc.
- **Údaje sa nenačítali:** overte internetové pripojenie a skúste načítanie zopakovať.
- **Chýbajú doklady:** overte spoločnosť, vybrané predajné miesta a obdobie. Doklady bez položiek sa nezobrazujú. Ak sa žurnál počas načítania menil, načítanie zopakujte.

Technické informácie pre vývojárov sú v [technickej dokumentácii](TECHNICKA_DOKUMENTACIA.md).
