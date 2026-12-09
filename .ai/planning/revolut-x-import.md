# Revolut X import (RVX)

2026-12-07 · @Brian · **Estado:** sección 2 en revisión (ver "Hallazgos de la review"). Sección 3 pendiente del agente.

> Formato: `_template.md`. Niveles: 1 Negocio → 2 Producto → 3 Tech → 4 Estado.

---

## 1 · Negocio

- **Problema:** la crypto comprada en Revolut X vive fuera de Babylon. El dashboard la lee de una copia que se actualiza a mano y queda vieja después de cada compra; en crypto no hay costo ni P&L.
- **Por qué ahora:** el plan crypto compra por tramos semanales en Revolut X; cada tramo tiene que verse sin intervención manual.
- **Resultado esperado:** después de cada compra, `get_portfolio` muestra unidades, invertido, P&L y peso de Revolut X junto a Trade Republic y MetaMask, y el dashboard borra su copia manual.
- **North star:** "one place for all my holdings across brokers": Revolut X es el segundo broker.
- **Entra:** compras y ventas spot, comisiones, envíos a MetaMask y recepciones, cash EUR de Revolut X, import repetible sin duplicados. **No entra:** poner órdenes, staking y recompensas, sub-cuentas, cálculo fiscal, precios históricos, lectura directa con API key (v2).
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

1. **R1 · Tool nueva `import_revolut_x_transactions`**, mismo contrato que el import de TR: `imported`, `skippedDuplicates`, `errors`.
2. **R2 · Mapeo por tipo.** `buy` → Buy (unidades = `destination.amount`); `sell` → Sell con cantidad positiva (unidades = `source.amount`); `send` → transferencia de salida; `receive` → transferencia de entrada; `stake`, `un_stake`, `reward` → `errors` con motivo.
3. **R3 · Fecha** = `processed_date` en UTC, con hora (hay varias compras el mismo día).
4. **R4 · Estados.** Solo `completed`. Si un id ya importado vuelve como `reverted`, se borra la transacción y se avisa.
5. **R5 · Dedupe** por id de Revolut X: reimportar no agrega nada.
6. **R6 · Comisión** leída de cada movimiento, nunca de un % fijo. En EUR = `source.amount` × `fee` ÷ (`destination.amount` + `fee`). Se guarda también en unidades de la crypto, para cuadrar saldos. El costo total de la compra es `source.amount` (comisión incluida). ⚠ Ver hallazgo H2.
7. **R7 · Securities.** BTC, ETH, SOL, LINK → `{X}-EUR`; HYPE → `HYPE32196-USD` (Yahoo no tiene HYPE-EUR), valuado en EUR vía Multi-currency Fase 1. Moneda sin security → `errors`, no corta el resto.
8. **R8 · Broker.** Cada transacción y cada saldo de cash tiene broker. Lo existente es Trade Republic.
9. **R9 · Cash EUR de Revolut X** se carga desde `revx_get_balances` por broker. Las compras se pagan desde la cuenta Revolut, así que no restan cash de Revolut X.
10. **R10 · Envío a MetaMask** baja unidades de Revolut X, no realiza P&L, y registra el costo de lo que sale para el día que las wallets tengan costo.
11. **R11 · Moneda.** Si aparece una compra contra USD, se registra en USD con las reglas de Multi-currency.

### Contrato con los clientes

| Tool | Cambio |
| --- | --- |
| `import_revolut_x_transactions` (nueva) | Recibe el detalle de los movimientos tal como lo da el conector |
| `get_portfolio` | Posiciones crypto con unidades, invertido y P&L de Revolut X; desglose por broker; cash = suma de brokers con detalle por broker; HYPE en EUR |
| `get_transactions` | `broker` y, si es de Revolut X, su id externo; tipos de transferencia |
| `set_cash_balance` | Acepta `broker`; sin él sigue siendo Trade Republic |
| `get_rebalancing` | Sin cambios de lógica |

### Fases

| Fase | Entrega | Hecho cuando |
| --- | --- | --- |
| A · Broker | Broker en transacciones y cash; lo existente queda en Trade Republic | Todo lo existente es Trade Republic y `get_portfolio` no cambia |
| B · Import | Tool nueva, R1–R7, R10 | Importado el historial, las unidades por moneda coinciden con `revx_get_balances` |
| C · Portfolio por broker | Desglose por broker, cash por broker | AC-RVX-5 y AC-RVX-6 en verde |

Depende de: Multi-currency Fase 1 (HYPE en EUR).

### Criterios de aceptación

_Con fixtures sintéticos (el repo es público). La verificación contra los saldos reales se hace a mano, fuera del repo._

- [ ] **AC-RVX-1** · Importado el historial completo, las unidades por moneda coinciden al último decimal con `revx_get_balances` del mismo momento. *(R2, R5)*
- [ ] **AC-RVX-2** · Importar dos veces lo mismo da `imported = 0` y `skippedDuplicates` = filas. *(R5)*
- [ ] **AC-RVX-3** · Un movimiento `pending` o `failed` no se importa; uno `reverted` ya importado se borra y se informa. *(R4)*
- [ ] **AC-RVX-4** · Una compra de €1.000 que recibe 0,0198 BTC netos con comisión 0,0002 BTC queda con comisión €10,00 (1%), leída del movimiento, y costo total €1.000,00. *(R6)*
- [ ] **AC-RVX-5** · `get_portfolio` devuelve las cripto con invertido y P&L de Revolut X y el valor de mercado de Revolut X queda dentro de ±1% del total de `revx_get_balances`. *(R8)*
- [ ] **AC-RVX-6** · Las posiciones y el cash de Trade Republic no cambian. *(R8, R9)*
- [ ] **AC-RVX-7** · HYPE aparece valuado en EUR. *(R7)*
- [ ] **AC-RVX-8** · Una moneda sin security y un `stake` aparecen en `errors` y no cortan el resto. *(R2, R7)*
- [ ] **AC-RVX-9** · Un `send` baja unidades de Revolut X sin P&L realizado. *(R10)*

### Decisiones

| Fecha | Decisión | Por qué |
| --- | --- | --- |
| 2026-12-07 | v1 vía conector + Claude, sin credenciales en Babylon | Rule 0; v2 con API key queda fuera |
| 2026-12-07 | Comisión leída de cada movimiento | El % depende del plan de Revolut |
| 2026-12-09 | HYPE en EUR vía Multi-currency, sin FX client propio | Un único punto de conversión |

### Hallazgos de la review (2026-12-09)

- **H1 · Datos personales en un repo público.** La versión anterior de este archivo tenía saldos, montos e id de transacción reales. Se reemplazaron por fixtures sintéticos, pero siguen en el historial de git.
- **H2 · Comisión contada dos veces.** La versión anterior decía precio = `source.amount` ÷ unidades y además comisión = €12,40. Como el costo de un Buy es unidades × precio + comisión, el costo daba €1.265,40 en vez de €1.253. Corregido: el precio por unidad sale de (`source.amount` − comisión EUR) ÷ unidades, para que el costo total sea `source.amount`. ⚑ Confirmar.
- **H3 · Unidades: ¿bruto o neto?** `destination.amount` viene neto de la comisión; se registran las unidades netas (las que realmente están en la cuenta). ⚑ Confirmar.
- **H4 · Transferencias sin decisión de modelo.** R10 pide registrar el costo de lo que sale, pero no hay criterio para el `receive` (¿costo 0, informado, o sin costo como las wallets?). Hoy no hay ninguno: se puede dejar en `errors` en v1, como staking.
- **H5 · Implementación no encontrada en GitHub.** No hay código de Revolut X en `main` ni en ramas remotas: la review de lo construido queda pendiente del push.

**Gate → Definition of Ready:** pendiente de H2–H4.

### Preguntas abiertas

- **Fee en ventas:** confirmar con una venta real si la comisión de un `sell` viene en EUR (`destination`) o en la crypto (`source`).

---

## 3 · Tech

_Pendiente: la escribe el agente de babylon-api (o la reconstruye a partir de lo implementado)._

**Gate → Tech aprobada** (pendiente)

---

## 4 · Estado

| Fase | Estado | PR |
| --- | --- | --- |
| A · Broker | Sin evidencia en `main` | — |
| B · Import | Sin evidencia en `main` | — |
| C · Portfolio por broker | Sin evidencia en `main` | — |
