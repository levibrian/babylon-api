# Multi-currency (FX)

2026-12-09 · @Brian · **Estado:** Ready (sección 2 cerrada). Sección 3 pendiente del agente.

> Formato: `_template.md`. Niveles: 1 Negocio → 2 Producto → 3 Tech → 4 Estado.

---

## 1 · Negocio

- **Problema:** una transacción no tiene moneda; todo se asume EUR. Además `Security.Currency` y `MarketPrice.Currency` se guardan pero nadie los lee: un precio en USD se suma como si fuera EUR.
- **Por qué ahora:** Trade Republic es todo EUR y hasta hoy no hacía falta. La crypto ya lo exige (HYPE cotiza en USD en Yahoo) y en el futuro puede haber otro broker con transacciones en otra moneda.
- **Resultado esperado:** puedo registrar una transacción en cualquier moneda (1 transacción = 1 moneda) y Babylon me da valor, costo, P&L y rebalanceo en EUR correctos, con el tipo de cambio de cada día.
- **North star:** "one place for all my holdings across brokers": sin multi-currency, un broker o activo fuera de EUR no puede entrar bien.
- **Entra:** moneda por transacción, conversión a EUR, valuación de precios no-EUR, tasas diarias. **No entra:** otra moneda base que no sea EUR, cash por moneda (Fase 3), pares crypto contra stablecoins, reportes fiscales.
- **Prioridad:** alta. La Fase 1 destraba HYPE en Revolut X.

**Gate → ¿vale la pena?** Sí (2026-12-08)

---

## 2 · Producto

### Conceptos

| Concepto | Qué es |
| --- | --- |
| Moneda de la transacción | En qué moneda se pagó o cobró. Precio, comisión e impuesto están en esa moneda |
| Tasa de la transacción | Cuántos EUR valía 1 unidad de esa moneda el día de la operación |
| Moneda de cotización | En qué moneda publica el precio el proveedor (Yahoo) |
| Moneda base | En qué se reporta todo: EUR, fija en v1 |
| Tasa de mercado | Tasa oficial ECB del día, para valuar hoy y para completar transacciones sin tasa del broker |

Regla de oro: los montos se guardan en su moneda original con la tasa al lado. El valor en EUR se calcula, no se guarda. Crypto no es una moneda en este modelo: BTC, HYPE, etc. siguen siendo securities.

### Reglas de negocio

1. **R1 · Una moneda por transacción.** Precio, comisión e impuesto en esa moneda. Si un broker cobra la comisión en otra moneda, el import la convierte antes de guardar.
2. **R2 · Resolución de la tasa.** Prioridad: tasa del broker o del usuario → si la moneda es EUR, 1 → tasa ECB de la fecha de la operación. La del broker manda porque es lo que realmente se pagó.
3. **R3 · Estado de la tasa.** *Final:* tasa del broker, EUR, o ECB del mismo día; no se toca más salvo edición. *Provisional:* todavía no hay tasa ECB del día (operación antes de las 16:00 CET o servicio caído); se usa la última tasa disponible. *Pending:* no hay ninguna tasa para esa moneda; se guarda sin tasa. Un job diario pasa Provisional y Pending a Final y recalcula el P&L de esa security.
4. **R4 · Moneda no cubierta por la ECB** sin tasa del broker → se rechaza con un error que dice qué falta.
5. **R5 · Costo en EUR** = monto total de la compra × su tasa. Cada lote FIFO arrastra su costo en EUR.
6. **R6 · P&L realizado en EUR** = (venta × tasa de la venta) − costo FIFO en EUR. Cada pata al cambio de su fecha (criterio de Hacienda); el efecto divisa queda dentro del P&L. El P&L realizado guardado pasa a estar siempre en EUR.
7. **R7 · Valuación de hoy:** precio × unidades, convertido de su moneda de cotización a EUR con la última tasa ECB. Sin tasa → la posición queda Partial con motivo, nunca se valúa en silencio como EUR.
8. **R8 · Monedas mezcladas:** una misma security puede tener transacciones en monedas distintas; FIFO en EUR lo resuelve.
9. **R9 · Dividendos** como una venta (neto × tasa del día de cobro). **Splits** no tienen montos.
10. **R10 · Edición:** si cambia la fecha o la moneda y la tasa era ECB o EUR, se resuelve de nuevo. Si era del broker o manual, se mantiene salvo que llegue una tasa nueva.
11. **R11 · Redondeo:** precisión completa en todo cálculo; 2 decimales solo al mostrar.
12. **R12 · Montos por posición en EUR**; el precio de mercado también en su moneda original para poder leerlo contra Yahoo.
13. **R13 · Cash** sigue siendo un monto en EUR en v1.
14. **R14 · Fin de semana y feriados:** se usa la última tasa publicada antes de esa fecha, con su fecha real registrada.

### Flujos

```mermaid
flowchart LR
    A[Usuario / LLM / Import] -->|moneda, tasa?| B{¿Moneda EUR?}
    B -- sí --> F[Tasa 1 · Final]
    B -- no --> C{¿Trae tasa del broker?}
    C -- sí --> G[Tasa broker · Final]
    C -- no --> D{¿Hay tasa ECB del día?}
    D -- sí --> H[Tasa ECB · Final]
    D -- no, pero hay una anterior --> P[Última tasa · Provisional]
    D -- no hay ninguna --> N[Sin tasa · Pending]
    C -. moneda fuera de ECB .-> X[Error: mandá la tasa]
    P & N -->|job diario 16:30 CET| H
```

```mermaid
flowchart LR
    U[get_portfolio] --> L[Lotes FIFO con costo en EUR]
    L --> M[Precio de mercado en su moneda]
    M --> T[Última tasa ECB]
    T --> R[Valor · P&L · % · rebalanceo en EUR]
    T -. sin tasa .-> PA[Posición Partial + motivo]
```

### Contrato con los clientes

| Tool | Cambio |
| --- | --- |
| Crear / editar transacción | Acepta `currency` (default EUR, no rompe nada) y `fxRateToEur` opcional (siempre EUR por 1 unidad de `currency`) |
| `get_transactions` | Cada transacción trae `currency`, `fxRateToEur`, `fxRateSource`, `fxRateStatus`, `fxRateDate` y `totalAmountBase` en EUR (`null` si Pending) |
| `get_portfolio` | `baseCurrency`; por posición `priceCurrency`, precio original, tasa usada y montos en EUR; `Partial` si falta una tasa |
| `get_rebalancing` | Sin cambios de lógica |
| `get_fx_rate` (nueva) | `{from, to, date?}` → tasa y fecha real de la observación |
| `import_trade_republic_csv` | Sin cambios: todo TR es EUR |
| `import_revolut_x_transactions` (planned) | Usa la misma conversión, sin FX client propio |

Para el dashboard: Fase 3 agrega exposición por moneda en `get_portfolio`.

### Fases

| Fase | Entrega | Hecho cuando |
| --- | --- | --- |
| 0 · Auditoría | Listar securities con moneda de cotización ≠ EUR | Lista conocida. Si hay alguna además de HYPE, la Fase 1 es un bugfix |
| 1 · Tasas y valuación | Tasas ECB diarias guardadas, conversión única, valuación de precios no-EUR, `get_fx_rate` | HYPE aparece en `get_portfolio` valuado en EUR y ninguna posición en EUR cambia de valor |
| 2 · Transacciones con moneda | R1–R14, migración del historial a EUR | AC-FX-1 a AC-FX-8 en verde |
| 3 · Exposición y cash por moneda | Exposición por moneda en `get_portfolio`, P&L separado en efecto precio vs divisa, cash por moneda | A definir después de la Fase 2 |

### Criterios de aceptación

- [ ] **AC-FX-1** · Tras migrar, todas las transacciones quedan en EUR con tasa 1 y `get_portfolio` da exactamente los mismos números que antes. *(R2, R13)*
- [ ] **AC-FX-2** · Compra de 10 acciones a 100 USD con comisión 1 USD el día D (1 EUR = 1,0500 USD) → costo €953,33. Test con tasa inyectada, sin red. *(R5)*
- [ ] **AC-FX-3** · Venta de esas 10 a 110 USD, comisión 1 USD, día D2 (1 EUR = 1,1000 USD) → ingreso €999,09 → P&L realizado €45,76. *(R6, R8)*
- [ ] **AC-FX-4** · Una compra en sábado usa la tasa del viernes, guarda la fecha del viernes y queda Final. *(R14)*
- [ ] **AC-FX-5** · Una compra en USD hoy a las 10:00 queda Provisional con la tasa de ayer; después del job de las 16:30 queda Final con la de hoy y su P&L recalculado. *(R3)*
- [ ] **AC-FX-6** · Con el servicio de tasas caído y sin ninguna tasa para la moneda, la transacción queda Pending, `get_portfolio` marca Partial, y cuando el servicio vuelve el job la deja Final. *(R3, R7)*
- [ ] **AC-FX-7** · Una moneda fuera de la ECB sin tasa del broker se rechaza con un error que dice qué falta. *(R4)*
- [ ] **AC-FX-8** · Si el servicio de tasas no responde, `get_portfolio` sigue funcionando con la última tasa guardada. *(R7)*
- [ ] **AC-FX-9** · Ningún cálculo usa `double` y ninguna feature convierte por su cuenta: hay un único punto de conversión. *(R11)*

### Decisiones

| Fecha | Decisión | Por qué |
| --- | --- | --- |
| 2026-12-08 | Fuente de tasas: Frankfurter v2 filtrado a ECB (`providers=ecb`) | Gratis, sin key ni cuotas, open source. ECB es la referencia oficial en la zona euro y es determinística (v2 por defecto mezcla 112 bancos) |
| 2026-12-09 | Moneda base fija EUR en v1 | Rule 0: un solo usuario, todo en EUR |
| 2026-12-09 | Cash por moneda en Fase 3 | No hay cash fuera de EUR hoy |
| 2026-12-09 | Trade Republic sigue todo en EUR | TR opera en EUR; la necesidad es crypto y un broker futuro |
| 2026-12-09 | La tasa del broker manda sobre la ECB | Es lo que realmente se pagó |
| 2026-12-09 | Operaciones del día y servicio caído → Provisional/Pending, las finaliza el job | No bloquea imports; el job solo toca lo no final |
| 2026-12-09 | `get_fx_rate` entra en Fase 1 | Barata, deja que el LLM explique un número |

**Gate → Definition of Ready**
- [x] Cero preguntas abiertas
- [x] Cada regla tiene al menos un AC (R9, R10, R12 se cubren con tests del plan Tech)
- [x] Cada fase tiene "hecho cuando"

---

## 3 · Tech

_Pendiente: la escribe el agente de babylon-api. Abajo, insumos de la review de producto para que valide o descarte; no son decisiones tomadas._

- Hoy `Transaction` no tiene moneda; `Security.Currency` y `MarketPrice.Currency` existen y no se leen en ningún cálculo (`PortfolioService` / `PortfolioCalculator`).
- **Ya existe (Revolut X Fase C, 2026-12-08):** `Security.QuoteCurrency` (null = EUR, se setea solo desde Yahoo) e `IFxRateClient`/`FrankfurterFxClient` en `Infrastructure/Fx/` (Frankfurter v1 `api.frankfurter.app`, tasa del día, devuelve `null` si falla). `PortfolioService` ya convierte el precio de mercado a EUR cuando `QuoteCurrency != EUR`. La Fase 0 y parte de la Fase 1 arrancan de acá: reusar ese cliente (pasarlo a v2 con `providers=ecb` y fecha) en vez de crear otro, y aclarar qué queda de `Security.Currency`/`MarketPrice.Currency` frente a `QuoteCurrency`.
- Idea de modelo: tabla de tasas `(Date, Base, Quote, Rate, Source)` en convención ECB (1 EUR = X), y en `Transaction` `Currency`, `FxRateToEur`, `FxRateSource`, `FxRateStatus`, `FxRateDate`. Migración nullable → backfill EUR/1 → NOT NULL.
- Idea de componentes: proveedor de tasas detrás de interfaz en `Infrastructure/` (IHttpClientFactory), un único conversor, y un job en el Worker L-V 16:30 CET que guarda tasas y finaliza transacciones no finales.
- `RealizedPnlBackfillJob` y `PortfolioCalculator` (lotes, `ProcessSellTransactionFIFO`) son los puntos donde entra la tasa.
- Frankfurter: `/v2/rates?date=YYYY-MM-DD&base=EUR&quotes=USD&providers=ecb` (fecha) y `from`/`to` (rango). No se probó en vivo: smoke test primero.
- Riesgos: invertir la dirección de una tasa; recalcular P&L histórico de forma no determinística.

**Gate → Tech aprobada** (pendiente)

---

## 4 · Estado

| Fase | Estado | PR |
| --- | --- | --- |
| 0 · Auditoría | Pendiente | — |
| 1 · Tasas y valuación | Pendiente | — |
| 2 · Transacciones con moneda | Pendiente | — |
| 3 · Exposición y cash por moneda | Sin definir | — |
