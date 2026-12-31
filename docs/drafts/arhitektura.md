# Arhitektura sustava (draft)

> Građa za poglavlje o implementaciji. Opisuje stanje nakon 1. faze.

## Pregled

```mermaid
flowchart LR
  B[Preglednik] -- "REST: naredbe i podaci" --> A[Backend]
  A -- "SignalR: status i bacanja" --> B
  A <--> D[(PostgreSQL)]
  subgraph PC [Korisnikovo računalo]
    G[Agent] -- pokreće i gasi --> S[CS2 server s pluginom]
    S <-- WebSocket --> G
  end
  G -- "SignalR, vezu otvara agent" --> A
```

| Dio | Odgovornost |
|---|---|
| Preglednik | Karta, upute, pokretanje vježbe i prikaz rezultata |
| Backend | Podaci o mapama i lineupima, ocjena bacanja, spremanje pokušaja |
| Agent | Priprema i pokretanje CS2 servera, prosljeđivanje poruka |
| Plugin | Teleport igrača i mjerenje bacanja |

Plugin razgovara samo s agentom na istom računalu i ne zna ništa o internetu. Agent sam otvara vezu prema backendu, pa korisnik ne mora otvarati portove na usmjerivaču.

## Tijek jedne vježbe

```mermaid
sequenceDiagram
  participant P as Preglednik
  participant B as Backend
  participant A as Agent
  participant S as Plugin
  P->>B: pokreni server (mapa)
  B->>A: StartServer
  A->>S: pokreće CS2 server
  S->>A: PluginReady
  A->>B: status Running
  B->>P: status Running
  P->>B: učitaj lineup
  B->>A: LoadLineup
  A->>S: LoadLineup
  Note over S: teleport, pogled, granata u ruci
  S->>A: ThrowLanded
  A->>B: ThrowLanded
  Note over B: izračun odstupanja i spremanje
  B->>P: rezultat i putanja
```

## Model podataka

- **Map** i **MapVersion:** mape se s vremenom mijenjaju, pa lineupi pripadaju verziji mape. Verzija nosi i podatke za preračun na radarsku sliku.
- **Target:** mjesto na kojem granata treba djelovati.
- **Lineup** i **LineupStep:** jedan način da se pogodi cilj, s pozicijom, kutom, tehnikom, dopuštenim odstupanjem i koracima upute.
- **PracticeSession** i **Attempt:** jedno pokretanje servera i pojedina bacanja, s putanjom u obliku JSON-a.

## Ocjena bacanja

Uspoređuje se mjesto djelovanja granate s ciljem. Bacanje je uspješno ako je trodimenzionalna udaljenost unutar dopuštenog odstupanja lineupa. Uz to se računaju razlika u poziciji, kutu i tehnici, pa sučelje može navesti vjerojatan razlog promašaja.

Kod bacanja iz skoka početna je pozicija mjesto na kojem je igrač zadnji put stajao na tlu, a ne točka u zraku iz koje je granata puštena.

Preračun na radarsku sliku: `x = (X - X0) / m`, `y = (Y0 - Y) / m`, gdje je (X0, Y0) položaj gornjeg lijevog kuta slike u svijetu igre, a m broj jedinica po pikselu. Za Mirage je X0 = -3230, Y0 = 1713 i m = 5.

## Sigurnost

- Igra kojom korisnik igra na mreži se ne mijenja. Plugin postoji samo u zasebnoj kopiji servera, a agent odbija mapu unutar Steam biblioteke.
- Agent i CS2 server slušaju samo na `127.0.0.1`. Plugin se agentu predstavlja tokenom koji nastaje pri svakom pokretanju servera.
- Agent prima samo četiri poznate naredbe, nikad tekst za konzolu servera.
- Backend odbija zahtjeve s drugih web stranica i agenta bez ključa.

U 1. fazi nema korisničkih računa, pa su ključ agenta i jedan lokalni korisnik privremeno rješenje. Prije objave na internetu treba ih zamijeniti prijavom.

## Otpornost

| Kvar | Ponašanje |
|---|---|
| CS2 server se sruši ili korisnik zatvori prozor | Web prikazuje da je server stao i nudi ponovno pokretanje |
| Backend se ponovno pokrene | Agent i preglednik se sami spoje, a server nastavlja raditi |
| Agent se sruši | Web prikazuje da agent ne radi, a sljedeće pokretanje ukloni zaostali server |

Prva dva slučaja isprobana su sa simulatorom, a treći s pravim CS2 serverom.

## Testiranje

Simulator zamjenjuje igru: spaja se kao plugin i na učitani lineup odgovara bacanjem. Tako se cijeli tok može provjeriti bez pokretanja igre. Automatski testovi pokrivaju preračun koordinata, ocjenu bacanja, poruke, logiku plugina i put bacanja od agenta do baze i preglednika.
