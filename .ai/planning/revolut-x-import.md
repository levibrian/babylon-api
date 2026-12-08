# Spec: import de Revolut X en Babylon

Dec 7, 2026 · @Brian

**Status: spec cerrada, sin construir (2026-12-08, revisada tras grilling).** v1: import vía conector + tool nueva `import_revolut_x_transactions`, sin credenciales guardadas. v2 (lectura directa con API key, job diario) queda fuera.

## Plan de implementación (3 fases)

- **Fase A — Broker. [Hecho 2026-12-08]** Columna `Broker` (string, no enum) en `Transaction` y `CashBalance`. Migración: nullable → backfill `"Trade Republic"` en todo lo existente → NOT NULL. `set_cash_balance` acepta `broker` opcional (default `"Trade Republic"`, no rompe nada).
  - **`CashBalance` cambió de PK=`UserId` a PK=`(UserId, Broker)`** desde Fase A, no en Fase C — evita re-migrar cuando llegue `cashByBroker`. `User.CashBalance` (1:1) pasó a `User.CashBalances` (1:N).
  - **Allow-list de brokers**, no tabla: `SupportedBrokers` (`Features/Investments/Shared/SupportedBrokers.cs`) con `TradeRepublic`/`RevolutX` como únicos valores válidos hoy. `CashBalanceService.UpdateManualBalanceAsync` tira `ArgumentException` si `broker` no matchea — cubre el único punto donde `broker` entra como string libre (`set_cash_balance` MCP tool). Se descartó una tabla `Broker` (FK/seed/join) por ser estructura especulativa para un set cerrado de 2 valores fijados en código, no input de usuario.
  - Migración `20261208163249_AddBrokerToTransactionAndCashBalance` aplicada a `babylon_dev`. 469/471 tests (2 skips preexistentes).
- **Fase B — Import tool. [Hecho 2026-12-08]** `import_revolut_x_transactions`, mapeo por tipo. Reusa `ImportSource`/`ImportFingerprint` (las mismas columnas del import de TR) para el dedupe — no hacen falta columnas nuevas. `FrankfurterFxClient`/`Security.QuoteCurrency` para HYPE en EUR quedan en Fase C (son de `get_portfolio`, no del import).
  - `RevolutXTransactionParser` (puro): JSON de `revx_get_transaction` → filas. Buy: `fees` (EUR) = `source.amount × destination.fee ÷ (destination.amount + destination.fee)`, `sharePrice = (source.amount − fees) ÷ shares` para que `TotalAmount` (= `Amount + Fees`, fórmula existente de `Transaction`) reconstruya exacto a `source.amount` — el fee en cripto queda reflejado en `Fees` sin duplicarse en el costo base. Sell: `fees = 0` (pregunta abierta de la spec, sin dato real todavía), `sharePrice = destination.amount ÷ shares`. `pending`/`failed` se descartan en silencio; `reverted` se junta aparte (no es error) para que el service borre la transacción ya importada vía `TransactionService.Delete` (reusa su revert de cash balance). Tipo no soportado o moneda sin mapeo → `errors`.
  - **`CreateTransactionRequest.Timestamp`** (nuevo, `DateTime?`) — necesario porque Revolut X puede traer varias compras el mismo día; `Date` (`DateOnly?`) pierde la hora. `TransactionService.CreateTransactionEntity` usa `Timestamp` si viene, si no cae a `Date` como antes. No cambia el import de TR (nunca lo setea).
  - `ITransactionRepository.GetByImportFingerprintAsync` (nuevo) — único lookup que hacía falta para resolver `reverted` por id.
  - `ImportResult.Reverted` (nuevo `int`, default 0) — no afecta a TR.
  - 24 tests nuevos (parser puro + service + tool), 489/491 total (2 skips preexistentes).
- **Fase C — Portfolio. [Hecho 2026-12-08]** `get_portfolio` con desglose por broker, `get_transactions` con `broker`/`externalId`, `get_rebalancing` sin cambios de lógica (usa la base nueva).
  - **Cash multi-broker:** `PortfolioService.GetPortfolio` suma `GetBalanceAsync` sobre `SupportedBrokers.All` (hoy TR+Revolut X); `CashAmount` es la suma, `CashByBroker` (nuevo) el desglose.
  - **Broker breakdown por posición:** cada `PortfolioPositionDto.Brokers` (`[{broker, shares, invested, marketValue}]`) corre FIFO por separado por broker dentro de cada security — no combinado — porque una venta en Revolut X nunca puede consumir un lote comprado en Trade Republic (son cuentas físicamente distintas). Hoy es un no-op real (Brian no tiene ventas en Revolut X todavía) pero evita un bug silencioso el día que las haya. Wallets no entran en `Brokers` (siguen en `WalletsMarketValue`, sin costo base, como antes).
  - **HYPE en EUR:** `Security.QuoteCurrency` (nullable, migración `AddQuoteCurrencyToSecurity`, sin backfill — null implica EUR) + `FrankfurterFxClient` (`api.frankfurter.app`, sin key, devuelve `null` en cualquier fallo en vez de tirar, para no romper todo `get_portfolio` por un outage de FX). `SecurityService.CreateOrGetByTickerAsync` setea `QuoteCurrency` automáticamente desde la moneda que da Yahoo cuando no es EUR — mecanismo genérico, no un `if` para HYPE. `PortfolioService` resuelve un rate por moneda distinta (hoy solo USD) antes del loop de posiciones, y si el rate no está disponible trata el precio como sin dato (0), no como si el número en USD fuera EUR.
  - **`get_transactions`:** `TransactionDto.Broker` (siempre) + `ExternalId` (solo si `ImportSource == "RevolutX"`, igual al id de Revolut X usado como `ImportFingerprint`). `TransferIn`/`TransferOut` siguen sin existir — no hay `send`/`receive` real todavía (ver Fase B).
  - 23 tests nuevos, 499/501 total (2 skips preexistentes). Migración `AddQuoteCurrencyToSecurity` aplicada a `babylon_dev`.

## Decisiones de diseño (grilling 2026-12-08)

- **`send`/`receive`/`stake`/`un_stake`/`reward` NO se importan en v1** — van a `errors`, igual que antes. El historial real de Brian no tiene ninguno hoy, y construir `TransferIn`/`TransferOut` sin un caso real para probarlos es prematuro. Se construyen el día que aparezca una transferencia real a MetaMask (conecta con Phase 2 de External Wallets).
- **HYPE en EUR: `Security.QuoteCurrency` + Frankfurter, no un `if` especial para HYPE.** Yahoo da el precio de HYPE en USD (no existe `HYPE-EUR`). Se agrega `QuoteCurrency` a `Security` (nullable, implícito EUR hoy) — dice en qué moneda viene el precio de mercado de ese ticker, no la moneda de las transacciones. `PortfolioService` convierte vía `FrankfurterFxClient` (ECB, free, sin key — `api.frankfurter.app`) cuando `QuoteCurrency != EUR`. HYPE es el único caso real hoy, pero el mecanismo no queda hardcodeado a HYPE.
- **No es multi-currency.** Las transacciones de Revolut X ya llegan en EUR (`source.amount`); no se convierte costo base, no hay `TransactionCurrency`. Transacciones en monedas distintas de EUR (comprar en USD, etc.) es una feature separada y futura.
- **Parqueado para esa futura feature de multi-currency:** separar `Security` en `Security` (ISIN-level) + `Listing` (ticker-level: exchange, `QuoteCurrency`) — hoy `Security` ya es "listing" en la práctica (único por `Ticker`, `Isin` no único a propósito). Ver `.ai/ideas.md`. No se construye en esta feature — ningún holding tiene hoy el mismo ISIN en dos listings a la vez.
- **Fee en unidades de cripto: no se guarda.** `Fees` sigue siendo solo EUR (`numeric(18,4)`, ya existente). Ninguno de los criterios de aceptación lo necesita.

## Objetivo

Que Babylon tenga las compras, ventas y movimientos de Revolut X, para que `get_portfolio` sea la única fuente de todo el patrimonio: Trade Republic, Revolut X y MetaMask.

- **Hoy:** la crypto de Revolut X vive fuera de Babylon. El dashboard la lee de una copia que actualiza Claude a mano, y queda vieja después de cada compra.
- **Qué se gana:** el valor de Revolut X al día en cada `get_portfolio`, P&L y costo base reales para BTC, ETH, SOL, HYPE y LINK (hoy en crypto no hay P&L), y pesos y rebalanceo calculados sobre el total real.
- **Uso concreto:** el plan crypto compra por tramos semanales en Revolut X (4 lunes de €1.197 brutos hasta el 4/1/2027). Después de cada tramo, el dashboard tiene que reflejar la compra sin que nadie intervenga.

## Alcance

La v1 importa el historial de Revolut X y lo mantiene al día, con Claude pasando los datos del conector. Las órdenes no entran: Babylon sigue siendo solo de lectura sobre el broker. Que Babylon lea Revolut X por su cuenta, con la API key en un job diario, queda para una v2.

| Entra en v1 | Queda afuera |
| --- | --- |
| Compras y ventas spot contra EUR (y USD si las hubiera) | Poner órdenes en Revolut X |
| Comisiones de cada compra o venta | Staking y recompensas (hoy no hay) |
| Saldo en EUR de Revolut X como cash del broker | Sub-cuentas de Revolut X distintas de la 0 |
| Import repetible sin duplicados | Cálculo fiscal de crypto (sigue en babylon-fiscal-es) |
|  | Envíos a MetaMask y recepciones desde afuera (`send`/`receive` → `errors` hasta que haya un caso real) |
|  | Precios históricos para P&L de períodos pasados |

## Datos de origen

La fuente son dos tools del conector de Revolut X: `revx_get_transactions` lista los movimientos y da sus ids, y `revx_get_transaction` da el detalle de cada uno, con la comisión. Las órdenes no sirven: las compras se hacen desde la app de Revolut, así que `revx_get_historical_orders` vuelve vacío aunque haya compras (verificado con las del 7/12).

El detalle de cada movimiento llega así (compra real del tramo 1, 7/12/2026):

```json
{
  "id": "6b168904-68d2-aef9-9c25-9a7156649ce8",
  "status": "completed",
  "type": "buy",
  "source": { "currency": "EUR", "amount": "1253.00", "account": { "type": "revolut", "display_name": "Personal" } },
  "destination": { "currency": "BTC", "amount": "0.02756958", "fee": "0.00027556", "fee_currency": "BTC", "account": { "type": "revolut_x", "display_name": "Crypto Primary" } },
  "created_date": "2026-12-07T10:23:00.905Z",
  "processed_date": "2026-12-07T10:23:00.906Z",
  "description": "Exchanged to BTC"
}
```

| Dato | Detalle |
| --- | --- |
| Tipos | `buy`, `sell`, `send`, `receive`, `stake`, `un_stake`, `reward`. Hoy solo hay `buy` |
| Estados | `pending`, `completed`, `cancelled`, `failed`, `reverted`. Solo `completed` cuenta |
| Montos | Texto decimal (`"1253.00"`, `"0.02756958"`): parsear a `decimal`, nunca a `double` |
| Comisión | Solo en el detalle (`revx_get_transaction`): `destination.fee` y `destination.fee_currency`, en unidades de la crypto. `destination.amount` ya viene neto de la comisión. El % depende del plan de Revolut del usuario (Metal 0,99%, Ultra 0,49%) |
| Ventana | Máximo 90 días por llamada, 100 filas por página, se pagina con `next_cursor` |
| Historial | 14 movimientos, todos buy, desde el 2/9/2026 (DCA del 2/9, 30/9 y 1/12, y el tramo del 7/12). No hay envíos ni recepciones. Antes del 2/9 la cuenta está vacía (revisado hasta el 12/12/2025). La suma de las compras coincide al último decimal con los saldos de hoy (BTC, ETH y SOL verificados) |
| Saldos | `revx_get_balances` da el total por moneda: sirve para cuadrar el import, no para cargarlo |

## Requisitos funcionales

Una tool nueva, `import_revolut_x_transactions`, que funcione igual que `import_trade_republic_csv`: recibe lo que devuelve el conector, deduplica por id y responde con `imported`, `skippedDuplicates` y `errors`.

1. **Entrada.** `transactionsJson`: el detalle de cada movimiento, tal como lo devuelve `revx_get_transaction`. La lista de `revx_get_transactions` sirve para descubrir los ids, pero no trae la comisión. Claude hace las llamadas y se lo pasa. En la v1 Babylon no guarda credenciales de Revolut X.
2. **Mapeo por tipo.**

| Revolut X | Babylon | sharesQuantity | totalAmount | sharePrice |
| --- | --- | --- | --- | --- |
| `buy` | Buy | `destination.amount` | `source.amount` (EUR) | totalAmount ÷ shares |
| `sell` | Sell (cantidad positiva) | `source.amount` | `destination.amount` (EUR) | totalAmount ÷ shares |
| `send`, `receive`, `stake`, `un_stake`, `reward` | No se importan en v1: van a `errors` con motivo (ver "Decisiones de diseño") |  |  |  |

3. **Fecha.** `processed_date` en UTC. La hora se guarda: hay varias compras el mismo día.
4. **Estados.** Solo `completed`. Si un id ya importado vuelve como `reverted`, se borra la transacción y se avisa en la respuesta.
5. **Dedupe.** Por `id` de Revolut X, guardado como id externo. Reimportar la misma página no agrega nada.
6. **Comisión.** Se lee de cada transacción, nunca de un % fijo, porque cambia según el plan de Revolut. `fees` en EUR = `source.amount` × `fee` ÷ (`destination.amount` + `fee`). También se guarda la fee en unidades de la moneda, para cuadrar saldos. `totalAmount` sigue siendo `source.amount`: el costo base incluye la comisión, que es como cuenta fiscalmente. Ejemplo, BTC del 7/12: fee 0,00027556 BTC sobre 0,02756958 BTC netos por €1.253 → `fees` = €12,40 (0,99%).
7. **Securities.** Mapa fijo moneda → ticker: BTC → BTC-EUR, ETH → ETH-EUR, SOL → SOL-EUR, LINK → LINK-EUR, HYPE → HYPE32196-USD. Yahoo Finance no tiene HYPE-EUR, así que HYPE se valora en USD y se convierte a EUR. Una moneda sin security va a `errors` y no se importa.
8. **Broker.** Cada transacción guarda `broker = "Revolut X"` (las de TR, `"Trade Republic"`), para separar posiciones y cash por broker. Hoy Babylon no tiene ese concepto: ni `get_transactions` ni `get_portfolio` traen broker o cuenta. Es el cambio más grande de la feature.
9. **Cash en EUR.** Se toma de `revx_get_balances` y se carga con `set_cash_balance` por broker. Las compras se pagan desde la cuenta de Revolut, no desde Revolut X, así que no restan cash de Revolut X.
10. **Transferencias a MetaMask.** Fuera de v1 (ver "Decisiones de diseño") — `send`/`receive` van a `errors`. En el historial actual no hay ninguna; se construye cuando aparezca una real.

## Cambios en las tools existentes

`get_portfolio` es lo que consume el dashboard: tiene que devolver Revolut X sin que el cliente sume nada.

| Tool | Cambio |
| --- | --- |
| `get_portfolio` | Las posiciones crypto incluyen las unidades, el invertido y el P&L de Revolut X. Cada posición trae el desglose por broker (`brokers: [{broker, shares, invested, marketValue}]`). Las wallets se siguen sumando como hoy, sin costo base |
| `get_portfolio` | `cashAmount` pasa a ser la suma de todos los brokers, con `cashByBroker` al lado. `TotalMarketValue` y los % incluyen Revolut X |
| `get_portfolio` | HYPE valuada en EUR: `Security.QuoteCurrency="USD"` + `FrankfurterFxClient` convierte el precio de Yahoo a EUR antes de calcular market value |
| `get_transactions` | Cada transacción trae `broker` y, si es de Revolut X, `externalId`. Aparecen los tipos `TransferIn` y `TransferOut` |
| `set_cash_balance` | Acepta `broker`. Sin ese parámetro sigue siendo Trade Republic, para no romper nada |
| `get_rebalancing` | Sin cambios de lógica: usa la base nueva |

Con esto el dashboard borra su copia manual de Revolut X y lee la crypto directo de `get_portfolio`.

## Criterios de aceptación

La feature está lista cuando, importado todo el historial, las unidades de Revolut X en Babylon coinciden con `revx_get_balances`.

- [ ] Las unidades por moneda en Revolut X coinciden al último decimal con los saldos del 7/12/2026 10:36 UTC: BTC 0,03308777 · ETH 0,62731611 · SOL 10,7575 · HYPE 8,27183651 · LINK 66,23029956. Si no coinciden, falta historial o hubo transferencias.
- [ ] Las 5 compras del 7/12 suman €3.248 de invertido (BTC 1.253 · ETH 607 · SOL 426 · HYPE 481 · LINK 481).
- [ ] Importar dos veces la misma página da `imported = 0` y `skippedDuplicates` igual a las filas.
- [ ] Una fila `pending` o `failed` no se importa. Una moneda sin security aparece en `errors` y no corta el resto.
- [ ] `get_portfolio` devuelve BTC, ETH, SOL, HYPE y LINK con invertido y P&L de Revolut X, y el valor de mercado de Revolut X queda dentro de ±1% de `total_target_curr` de `revx_get_balances` (€3.853 al 7/12).
- [ ] HYPE aparece valuada en EUR.
- [ ] Las posiciones y el cash de Trade Republic no cambian.
- [ ] La compra de BTC del 7/12 queda con `fees` = €12,40 (0,00027556 BTC), leída de la transacción y no calculada con un %.

## Preguntas abiertas

- **Fee en ventas:** confirmar con una venta real si en un `sell` la fee viene en EUR (en `destination`) o en la crypto (en `source`). En el historial solo hay compras.
