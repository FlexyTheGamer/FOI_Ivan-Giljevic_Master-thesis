# 0001: SwiftlyS2 kao okvir za plugin

**Status:** prihvaćeno, 31.12.2026.

## Kontekst

Plugin na CS2 serveru mora teleportirati igrača, zabilježiti bacanje i javiti ga izvan igre. Uz to želimo snimati igračev unos, da ga bot može ponoviti nakon ažuriranja igre.

## Opcije

| Okvir | Za | Protiv |
|---|---|---|
| SwiftlyS2 1.6.1 | Gotov pristup igračevom unosu, uključujući pokrete unutar jednog ticka. Radi bez Metamoda. Izdan 31.12.2026. | Manja zajednica |
| CounterStrikeSharp 1.0.381 | Najveća zajednica i najviše primjera | API nema pristup igračevom unosu. Zadnje izdanje (24.11.2026.) starije je od trenutne verzije igre. |

## Odluka

SwiftlyS2. Kod koji ovisi o okviru drži se iza sučelja, pa je CounterStrikeSharp i dalje rezerva. CounterStrikeSharp nije isproban, jer je SwiftlyS2 zadovoljio uvjete.

## Tehnička provjera

CS2 1.42.0.2, mapa de_mirage. Referenca su lineupi iz Valveove datoteke `annotations/official/de_mirage/de_mirage.txt`, koja za svaki cilj navodi dopušteno odstupanje od 80 jedinica.

| Provjera | Rezultat |
|---|---|
| Plugin se učitava | da |
| Igrač se spaja na lokalni server | da, naredbom `connect 127.0.0.1:27015` i poveznicom `steam://connect` (ako igra nije upaljena, prvi klik je upali, a drugi spoji) |
| Naredba izvana teleportira igrača | da |
| Podaci o bacanju stižu izvan igre | da: pozicija, kut, brzina, putanja, mjesto pada |

Udaljenost mjesta pada od Valveova cilja, u jedinicama igre:

| Lineup | Vrsta | Igrač | Granata ispaljena bez lika | Bot, uspravno tijelo |
|---|---|---|---|---|
| Connector | iz skoka | 0,0 | nije mjereno | 485,9 |
| Cat | iz mjesta | 72,2 | 0,1 | 0,0 |
| CT | iz skoka | 19,1 | nije mjereno | 1320,9 |
| T Ramp | iz mjesta | 45,8 | 41,1 | 3,9 |
| Apts | iz mjesta | 31,3 | 6,1 | 2,3 |

Svih pet igračevih bacanja je unutar 80 jedinica. Igračeva bacanja iz mjesta izmjerena su dok je tijelo još bilo nagnuto (vidi dolje).

### Ponovljeno u aplikaciji nakon 1. faze

Tijelo je uspravno, a pogled se postavlja zasebno. Igrač je bacio dva lineupa:

| Lineup | Odstupanje kuta | Tehnika | Udaljenost od cilja |
|---|---|---|---|
| Cat | 0,10° | iz mjesta | 1,3 |
| Cat | 0,18° | iz mjesta | 776,5 |
| Connector | 0,03° | iz skoka | 1,0 |
| Connector | 0,07° | iz skoka | 1,4 |
| Connector | 0,21° | iz skoka | 391,1 |
| Connector | 22,03° | iz mjesta umjesto iz skoka | 1235,8 |

Apts, T Ramp i CT nisu ponovljeni.

## Što smo naučili

- **Teleport s nagibom pogleda naginje i tijelo lika.** To izgleda krivo i pomiče točku iz koje granata polazi. Zato se teleportu daje samo vodoravni kut, a pogled se postavlja zasebno. Kod bota je odstupanje za Cat time palo sa 72,2 na 0,0.
- **Klijent ponavlja iste naredbe** za slučaj gubitka paketa. Pri snimanju unosa treba ih razlikovati po rednom broju.
- **Događaj eksplozije ne stiže za granatu bez vlasnika**, pa se otvaranje dima čita izravno iz entiteta.
- **Bacanje iz skoka je u igri ujednačeno.** U pokusu s botom je šest različitih razmaka između skoka i puštanja granate (od -3 do 4 ticka) dalo isto odstupanje od cilja (21).

- **Mala razlika u kutu može značiti velik promašaj.** Kod promašaja s odstupanjem od oko 0,2° brzina izbačaja bila je ista kao kod pogotka, ali se granata ranije odbila i pala stotinama jedinica dalje. Zato dopušteno odstupanje treba mjeriti na mjestu pada, a ne po kutu.

## Poznato ograničenje

Bot vjerno ponavlja snimljena bacanja iz mjesta. Kod bacanja iz skoka s uspravnim tijelom pogled mu se pomakne prije izbacivanja granate i uzrok još nije pronađen. Prije popravka nagiba bot je igračeva bacanja iz skoka ponavljao uz odstupanje od 20,8 (Connector) i 109,7 (CT) jedinica. To treba riješiti prije automatske provjere lineupa u 2. fazi.
