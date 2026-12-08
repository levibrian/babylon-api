# Spec: import de Revolut X en Babylon

Dec 7, 2026 · @Brian

**Status: spec lista, sin construir (2026-12-07).** v1: import vía conector + tool nueva `import_revolut_x_transactions`, sin credenciales guardadas. v2 (lectura directa con API key, job diario) queda fuera.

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
| Envíos a MetaMask y recepciones desde afuera | Sub-cuentas de Revolut X distintas de la 0 |
| Saldo en EUR de Revolut X como cash del broker | Cálculo fiscal de crypto (sigue en babylon-fiscal-es) |
| Import repetible sin duplicados | Precios históricos para P&L de períodos pasados |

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
| `send` | Transfer out (nuevo) | `source.amount` | costo base proporcional | — |
| `receive` | Transfer in (nuevo) | `destination.amount` | 0 o costo informado | — |
| `stake`, `un_stake`, `reward` | No se importan en v1: van a `errors` con motivo |  |  |  |

3. **Fecha.** `processed_date` en UTC. La hora se guarda: hay varias compras el mismo día.
4. **Estados.** Solo `completed`. Si un id ya importado vuelve como `reverted`, se borra la transacción y se avisa en la respuesta.
5. **Dedupe.** Por `id` de Revolut X, guardado como id externo. Reimportar la misma página no agrega nada.
6. **Comisión.** Se lee de cada transacción, nunca de un % fijo, porque cambia según el plan de Revolut. `fees` en EUR = `source.amount` × `fee` ÷ (`destination.amount` + `fee`). También se guarda la fee en unidades de la moneda, para cuadrar saldos. `totalAmount` sigue siendo `source.amount`: el costo base incluye la comisión, que es como cuenta fiscalmente. Ejemplo, BTC del 7/12: fee 0,00027556 BTC sobre 0,02756958 BTC netos por €1.253 → `fees` = €12,40 (0,99%).
7. **Securities.** Mapa fijo moneda → ticker: BTC → BTC-EUR, ETH → ETH-EUR, SOL → SOL-EUR, LINK → LINK-EUR, HYPE → HYPE32196-USD. Yahoo Finance no tiene HYPE-EUR, así que HYPE se valora en USD y se convierte a EUR. Una moneda sin security va a `errors` y no se importa.
8. **Broker.** Cada transacción guarda `broker = "Revolut X"` (las de TR, `"Trade Republic"`), para separar posiciones y cash por broker. Hoy Babylon no tiene ese concepto: ni `get_transactions` ni `get_portfolio` traen broker o cuenta. Es el cambio más grande de la feature.
9. **Cash en EUR.** Se toma de `revx_get_balances` y se carga con `set_cash_balance` por broker. Las compras se pagan desde la cuenta de Revolut, no desde Revolut X, así que no restan cash de Revolut X.
10. **Transferencias a MetaMask.** Un `send` baja las unidades de Revolut X y no realiza P&L. El costo base de lo que sale se registra para que no se pierda el día que Babylon le dé costo a las wallets. En el historial actual no hay ninguna.

## Cambios en las tools existentes

`get_portfolio` es lo que consume el dashboard: tiene que devolver Revolut X sin que el cliente sume nada.

| Tool | Cambio |
| --- | --- |
| `get_portfolio` | Las posiciones crypto incluyen las unidades, el invertido y el P&L de Revolut X. Cada posición trae el desglose por broker (`brokers: [{broker, shares, invested, marketValue}]`). Las wallets se siguen sumando como hoy, sin costo base |
| `get_portfolio` | `cashAmount` pasa a ser la suma de todos los brokers, con `cashByBroker` al lado. `TotalMarketValue` y los % incluyen Revolut X |
| `get_portfolio` | HYPE valuada en EUR (convertir USD → EUR con el FX del día), como el resto |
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
