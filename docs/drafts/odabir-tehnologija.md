# Odabir tehnologija (draft)

> Građa za poglavlje „Metode i tehnike rada“. Oznake [n] upućuju na popis na kraju.

## Polazni zahtjevi

Aplikacija povezuje bazu lineupa s vježbom u igri. Iz toga slijede tri zahtjeva koja su odredila izbor tehnologija:

1. Web aplikacija mora pokrenuti CS2 server na korisnikovom računalu, što preglednik iz sigurnosnih razloga ne dopušta.
2. Rezultat bacanja mora se pojaviti na webu čim granata padne, bez osvježavanja stranice.
3. Server mora teleportirati igrača i izmjeriti bacanje, što igra sama ne nudi izvana.

## Pregled odabranog

| Dio | Tehnologija | Glavni razlog |
|---|---|---|
| Backend | ASP.NET Core na .NET 10 | Isti jezik kao plugin i agent, pa svi dijelovi dijele iste definicije poruka |
| Komunikacija uživo | SignalR | Slanje događaja pregledniku i samostalna obnova veze [1] |
| Baza | PostgreSQL | Relacijski model za lineupe i tip `jsonb` za putanje granata [2] |
| Pristup bazi | Entity Framework Core | Model i migracije u kodu |
| Frontend | React, TypeScript, Vite | Sučelje složeno od komponenti i provjera tipova |
| Karta | SVG | Oznake su elementi stranice: mogu se odabrati tipkovnicom i ostaju oštre pri povećanju |
| Plugin | SwiftlyS2 | Pristup igračevom unosu na trenutnoj verziji igre [3] |

## Zašto C# u svim serverskim dijelovima

Oba razmatrana okvira za CS2 pluginove koriste C#. Kad su u istom jeziku i agent i backend, poruka poput „granata je pala“ definirana je jednom, u zajedničkom projektu. Promjena koja bi pokvarila komunikaciju tada se otkriva pri prevođenju, a ne tek u igri.

## Okvir za plugin

Uspoređeni su SwiftlyS2 i CounterStrikeSharp. Presudio je pristup igračevom unosu, potreban za kasniju provjeru lineupa botom. Prije izgradnje aplikacije napravljena je tehnička provjera na pet Valveovih lineupa za Mirage. Svih pet igračevih bacanja palo je unutar dopuštenih 80 jedinica od cilja. Mjerenja su u [odluci 0001](../decisions/0001-plugin-okvir.md).

Pluginovi ovise o verziji igre i ažuriranje ih može onesposobiti. Zato se sav kod vezan uz SwiftlyS2 nalazi iza jednog sučelja (`IPracticeGame`), pa bi zamjena okvira zahvatila samo jednu klasu.

## Razmotreno i odbačeno

- **RCON** za upravljanje serverom: radi po načelu upita i odgovora, pa ne može sam javiti bacanje, a traži lozinku i otvoren port.
- **Udaljeni CS2 serveri:** korisnik ne bi ništa instalirao, ali bi svaki aktivni korisnik trošio serverske resurse.
- **Desktop aplikacija:** jednostavnije pokretanje servera, ali tema rada je web aplikacija.
- **Mikroservisi:** za projekt ove veličine donose više posla oko isporuke nego koristi. Backend je jedna aplikacija podijeljena na module.

## Postojeća rješenja

CS2 ima ugrađene Map Guides, koji sadrže poziciju, kut, uputu i cilj s dopuštenim odstupanjem. Provjera pogotka zato nije novost ovog rada. Doprinos je u povezivanju zajedničke baze lineupa na webu s vježbom u igri i spremljenim rezultatima.

## Izvori za provjeru

Datum pristupa i točan zapis dopuniti pri prijenosu u Word.

1. Microsoft, „Overview of ASP.NET Core SignalR“, learn.microsoft.com
2. PostgreSQL Global Development Group, „JSON Types“, postgresql.org/docs
3. SwiftlyS2, github.com/swiftly-solution/swiftlys2
