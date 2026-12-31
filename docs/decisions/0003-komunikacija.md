# 0003: SignalR prema backendu, WebSocket prema pluginu

**Status:** prihvaćeno, 31.12.2026.

## Odluka

| Veza | Protokol | Razlog |
|---|---|---|
| Preglednik i backend, naredbe i podaci | HTTP (REST) | Jednostavno i lako za testiranje |
| Backend prema pregledniku, događaji | SignalR | Rezultat bacanja mora stići bez osvježavanja stranice |
| Agent i backend | SignalR | Dvosmjerno, sam obnavlja vezu |
| Plugin i agent | WebSocket s JSON porukama | Ugrađen u .NET, pa plugin ne donosi dodatne biblioteke u proces igre |

RCON se ne koristi: radi po načelu upita i odgovora, pa ne može sam javiti bacanje, a traži i lozinku te otvoren port.

## Sigurnost

- Agent za plugin sluša samo na `127.0.0.1`, uz tajni token koji nastaje pri svakom pokretanju servera.
- Agent prihvaća samo poznate naredbe, nikad proizvoljan tekst za konzolu.
- Backend odbija zahtjeve s nepoznatih web stranica (provjera zaglavlja `Origin`).
