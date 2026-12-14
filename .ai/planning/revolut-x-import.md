# Revolut X import (RVX)

2026-12-07 · @Brian · **Estado:** Hecha (fases A, B y C en `main`, 2026-12-08). Reglas as-built movidas a `../features/revolut-x-import.md`. Falta verificar los AC contra los saldos reales (manual, fuera del repo).

> Formato: `_template.md`. Niveles: 1 Negocio → 2 Producto → 3 Tech → 4 Estado.

---

## 1 · Negocio

- **Problema:** la crypto comprada en Revolut X vive fuera de Babylon. El dashboard la lee de una copia que se actualiza a mano y queda vieja después de cada compra; en crypto no hay costo ni P&L.
- **Por qué ahora:** el plan crypto compra por tramos semanales en Revolut X; cada tramo tiene que verse sin intervención manual.
- **Resultado esperado:** después de cada compra, `get_portfolio` muestra unidades, invertido, P&L y peso de Revolut X junto a Trade Republic y MetaMask, y el dashboard borra su copia manual.
- **North star:** "one place for all my holdings across brokers": Revolut X es el segundo broker.
- **Entra:** compras y ventas spot contra EUR, comisiones, import repetible sin duplicados. **No entra:** poner órdenes, envíos a MetaMask y recepciones (hasta que haya un caso real), staking y recompensas, cash de Revolut X (R9), sub-cuentas, cálculo fiscal, precios históricos, transacciones en otra moneda (ver Multi-currency), lectura directa con API key (v2).
- **Prioridad:** alta.

**Gate → ¿vale la pena?** Sí (2026-12-07)

---

## 2 · Producto

### Conceptos

| Concepto | Qué es |
| --- | --- |
| Broker | Dónde vive una transacción y su cash: Trade Republic o Revolut X. Concepto nuevo en Babylon |
| Movimiento de Revolut X | Lo que devuelve el conector: compra, venta, envío, recepción, staking… con estado |
| Comisión | La cobra Revolut X en unidades de la crypto; el % depende del plan del usuario |

### Fuente de datos

El conector de Revolut X: `revx_get_transactions` lista los movimientos e ids; `revx_get_transaction` da el detalle con la comisión. Las órdenes no sirven (las compras desde la app no aparecen ahí). En v1 Claude llama al conector y le pasa el detalle a Babylon; Babylon no guarda credenciales.

| Dato | Detalle |
| --- | --- |
| Tipos | `buy`, `sell`, `send`, `receive`, `stake`, `un_stake`, `reward` |
| Estados | `pending`, `completed`, `cancelled`, `failed`, `reverted`. Solo `completed` cuenta |
| Montos | Texto decimal; nunca `double` |
| Comisión | Solo en el detalle (`destination.fee`, `destination.fee_currency`), en unidades de la crypto; `destination.amount` ya viene neto |
| Ventana | 90 días por llamada, 100 filas por página, paginado con cursor |

### Reglas de negocio

1. **R1 · Tool nueva `import_revolut_x_transactions`**, mismo contrato que el import de TR: `imported`, `skippedDuplicates`, `errors` (más `reverted`).
2. **R2 · Mapeo por tipo.** `buy` → Buy (unidades netas = `destination.amount`); `sell` → Sell con cantidad positiva (unidades = `source.amount`); `send`, `receive`, `stake`, `un_stake`, `reward` → `errors` con motivo.
3. **R3 · Fecha** = `processed_date` en UTC, con hora (hay varias compras el mismo día).
4. **R4 · Estados.** Solo `completed`. Si un id ya importado vuelve como `reverted`, se borra la transacción y se avisa.
5. **R5 · Dedupe** por id de Revolut X: reimportar no agrega nada.
6. **R6 · Comisión** leída de cada movimiento, nunca de un % fijo. En EUR = `source.amount` × `fee` ÷ (`destination.amount` + `fee`). Precio por unidad = (`source.amount` − comisión EUR) ÷ unidades, así el costo total es exactamente `source.amount` (comisión incluida, sin contarla dos veces). La comisión en unidades de crypto no se guarda.
7. **R7 · Securities.** BTC, ETH, SOL, LINK → `{X}-EUR`; HYPE → `HYPE32196-USD` (Yahoo no tiene HYPE-EUR), valuado en EUR con `Security.QuoteCurrency` + FX de Frankfurter. Moneda sin security → `errors`, no corta el resto.
8. **R8 · Broker.** Cada transacción y cada saldo de cash tiene broker. Lo existente es Trade Republic. Valores válidos: `Trade Republic`, `Revolut X`.
9. **R9 · Sin cash de Revolut X.** El dinero vive en la cuenta Revolut (fuera de Babylon) y la crypto llega directo a Revolut X, así que Revolut X no tiene cash propio que trackear: su `CashBalance` queda en 0 y las compras no restan cash de ningún broker en Babylon. Decidido por Brian 2026-12-09.
10. **R10 · FIFO por broker.** Una venta en Revolut X nunca consume un lote de Trade Republic.

### Contrato con los clientes

| Tool | Cambio |
| --- | --- |
| `import_revolut_x_transactions` (nueva) | Recibe el detalle de los movimientos tal como lo da el conector |
| `get_portfolio` | Posiciones con desglose por broker (`brokers: [{broker, shares, invested, marketValue}]`); `cashAmount` = suma de brokers, `cashByBroker` al lado; HYPE en EUR |
| `get_transactions` | `broker` siempre y, si es de Revolut X, `externalId` |
| `set_cash_balance` | Acepta `broker`; sin él sigue siendo Trade Republic |
| `get_rebalancing` | Sin cambios de lógica |

### Fases

| Fase | Entrega | Hecho cuando |
| --- | --- | --- |
| A · Broker | Broker en transacciones y cash; lo existente queda en Trade Republic | Todo lo existente es Trade Republic y `get_portfolio` no cambia |
| B · Import | Tool nueva, R1–R7 | Importado el historial, las unidades por moneda coinciden con `revx_get_balances` |
| C · Portfolio por broker | Desglose por broker, cash por broker, HYPE en EUR | AC-RVX-5, AC-RVX-6 y AC-RVX-7 en verde |

### Criterios de aceptación

_Con fixtures sintéticos (el repo es público). La verificación contra los saldos reales se hace a mano, fuera del repo._

- [ ] **AC-RVX-1** · Importado el historial completo, las unidades por moneda coinciden al último decimal con `revx_get_balances` del mismo momento. *(R2, R5)*
- [ ] **AC-RVX-2** · Importar dos veces lo mismo da `imported = 0` y `skippedDuplicates` = filas. *(R5)*
- [ ] **AC-RVX-3** · Un movimiento `pending` o `failed` no se importa; uno `reverted` ya importado se borra y se informa. *(R4)*
- [ ] **AC-RVX-4** · Una compra de €1.000 que recibe 0,0198 BTC netos con comisión 0,0002 BTC queda con comisión €10,00 (1%), leída del movimiento, y costo total €1.000,00. *(R6)*
- [ ] **AC-RVX-5** · `get_portfolio` devuelve las cripto con invertido y P&L de Revolut X y el valor de mercado de Revolut X queda dentro de ±1% del total de `revx_get_balances`. *(R8)*
- [ ] **AC-RVX-6** · Las posiciones y el cash de Trade Republic no cambian. *(R8, R9)*
- [x] **AC-RVX-7** · HYPE aparece valuado en EUR. *(R7)* — confirmado en vivo 2026-12-09 tras el fix de `QuoteCurrency` NULL en `SecurityService` (ver `revamp.md` Bugs fixed).
- [ ] **AC-RVX-8** · Una moneda sin security, un `send` y un `stake` aparecen en `errors` y no cortan el resto. *(R2, R7)*
- [ ] **AC-RVX-9** · Con una compra en cada broker y una venta en Revolut X, la venta consume solo el lote de Revolut X. *(R10)*

### Decisiones

| Fecha | Decisión | Por qué |
| --- | --- | --- |
| 2026-12-07 | v1 vía conector + Claude, sin credenciales en Babylon | Rule 0; v2 con API key queda fuera |
| 2026-12-07 | Comisión leída de cada movimiento | El % depende del plan de Revolut |
| 2026-12-08 | `send`/`receive`/`stake`/`un_stake`/`reward` a `errors` en v1 | No hay ningún caso real; se construyen con la primera transferencia a MetaMask (conecta con Wallets Fase 2) |
| 2026-12-08 | HYPE en EUR con `Security.QuoteCurrency` + `FrankfurterFxClient`, no un `if` para HYPE | Mecanismo genérico; la moneda se setea sola desde Yahoo al crear la security |
| 2026-12-08 | No es multi-currency: las compras de Revolut X ya llegan en EUR | Transacciones en otra moneda son la feature Multi-currency |
| 2026-12-08 | Comisión en unidades de crypto no se guarda; `Fees` sigue en EUR | Ningún AC lo necesita |
| 2026-12-08 | Broker como allow-list en código (`SupportedBrokers`), no tabla | Set cerrado de 2 valores; una tabla sería estructura especulativa |
| 2026-12-09 | Sin cash de Revolut X (R9) | Brian tiene el dinero en Revolut y la crypto va directo a Revolut X; no hay saldo que trackear |
| 2026-12-08 | Parqueado: separar `Security` (ISIN) de `Listing` (ticker) | Para Multi-currency; ver `.ai/ideas.md` |

### Hallazgos de la review (2026-12-09)

- **H1 · Datos personales en un repo público.** Versiones anteriores de este archivo tenían saldos, montos e id de transacción reales (también la versión del 08/12 en `main`). Acá se reemplazaron por fixtures sintéticos, pero siguen en el historial de git.
- **H2 · Comisión contada dos veces.** ✓ Resuelto en la implementación: precio = (`source.amount` − comisión EUR) ÷ unidades (R6).
- **H3 · Unidades brutas o netas.** ✓ Resuelto: se registran netas (`destination.amount`).
- **H4 · Transferencias sin modelo.** ✓ Resuelto: van a `errors` en v1.
- **H5 · Implementación no encontrada.** ✓ Ya está en `main` (4 commits del 08/12).

- **H6 · Cash fantasma en Revolut X (latente, para el agente).** Con R9, el cash de Revolut X tiene que quedar en 0, pero `TransactionService` llama a `CashBalanceService.ProcessTransactionAsync`/`RevertTransactionAsync` con `broker = "Revolut X"`. La compra no hace daño (`Math.Max(0, …)`), pero un `reverted` de una compra suma `source.amount` al cash de Revolut X y una venta suma lo cobrado, y los dos inflan `cashAmount` y la base de asignación. Hoy no pasó (cash de Revolut X = 0 al 09/12). Fix sugerido: que los movimientos de Revolut X no toquen cash. AC nuevo: **AC-RVX-10** · después de importar una compra, revertirla e importar una venta, el cash de Revolut X sigue en 0.

**Gate → Definition of Ready:** cumplido a posteriori (2026-12-09).

### Preguntas abiertas

- **Fee en ventas:** confirmar con una venta real si la comisión de un `sell` viene en EUR (`destination`) o en la crypto (`source`). Hoy el parser usa `fees = 0` en ventas.

---

## 3 · Tech

_Reconstruida desde lo implementado en `main` (2026-12-08)._

- **Fase A · Broker.** Columna `Broker` (string) en `Transaction` y `CashBalance`; migración nullable → backfill `"Trade Republic"` → NOT NULL (`20261208163249_AddBrokerToTransactionAndCashBalance`, aplicada a `babylon_dev`). `CashBalance` pasó de PK=`UserId` a PK=`(UserId, Broker)`; `User.CashBalance` → `User.CashBalances`. `SupportedBrokers` (`Features/Investments/Shared/`) valida; `CashBalanceService.UpdateManualBalanceAsync` tira `ArgumentException` con un broker desconocido.
- **Fase B · Import.** `RevolutXTransactionParser` (puro) + `RevolutXImportService`. Dedupe con `ImportSource`/`ImportFingerprint` (las mismas columnas del import de TR). `CreateTransactionRequest.Timestamp` (`DateTime?`) para guardar la hora. `ITransactionRepository.GetByImportFingerprintAsync` para resolver `reverted`, que borra vía `TransactionService.Delete` (revierte el cash). `ImportResult.Reverted`. 24 tests nuevos.
- **Fase C · Portfolio.** `PortfolioService` suma cash sobre `SupportedBrokers.All` (`CashByBroker`) y corre FIFO por broker dentro de cada security (`PortfolioPositionDto.Brokers`). `Security.QuoteCurrency` (nullable, null = EUR; migración `AddQuoteCurrencyToSecurity`) + `FrankfurterFxClient` (`api.frankfurter.app`, sin key, devuelve `null` si falla y el precio queda sin dato, no como EUR). `TransactionDto.Broker` y `ExternalId`. 23 tests nuevos, 499/501 en total.

**Gate → Tech aprobada:** implícita (construida y mergeada a `main`).

---

## 4 · Estado

| Fase | Estado | PR |
| --- | --- | --- |
| A · Broker | Hecha 2026-12-08 | `918a06e`, `646009c` (directo a `main`) |
| B · Import | Hecha 2026-12-08 | `f54b0c9` (directo a `main`) |
| C · Portfolio por broker | Hecha 2026-12-08 | `36b5949` (directo a `main`) |

Pendiente: verificar AC-RVX-1, -5 y -7 contra los saldos reales (manual, fuera del repo). Reglas as-built ya en `../features/revolut-x-import.md`.
