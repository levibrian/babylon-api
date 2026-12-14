# Reglas del perfil (PRR)

2026-12-13 · @Brian · **Estado:** Ready (2026-12-14)

> Formato: `_template.md`. Extiende Profiling (as-built en `../features/profiling.md`).

---

## 1 · Negocio

- **Problema:** las reglas de inversión de Brian viven en prosa, dentro del markdown del perfil. El Babylon Book las necesita como datos para armar sus avisos (recortar, salir, DCA, colchón). Hoy Claude las extrae y las guarda aparte, en el store del Book. Esa copia se puede desincronizar del perfil y no sirve para otros usuarios.
- **Por qué ahora:** el Book ya usa esas reglas (el 13/12 apareció un aviso de desincronización) y va a ser una app aparte, que tiene que funcionar para cualquier usuario.
- **Resultado esperado:** al guardar el perfil, las reglas estructuradas se guardan en el mismo paso, y `get_profile` las devuelve junto al markdown. El Book las lee directo de Babylon y deja de usar su copia.
- **North star:** "tells me exactly what to buy and sell": las reglas que deciden compras y ventas pasan a ser datos de la API, no prosa. Es el primer paso de la decisión "Actionable rules" de `../decisions.md`.
- **Entra:** guardar y devolver reglas estructuradas con el perfil, validar su formato. **No entra:** que la API evalúe las reglas (calcular qué recorte dispara hoy), el plan DCA por activo (ver `../ideas.md`), editar una regla suelta sin pasar por el perfil.
- **Prioridad:** media. Es chica y destraba el Book para cualquier usuario.

**Gate → ¿vale la pena?** Sí (2026-12-13, Brian pidió sumarla al roadmap)

---

## 2 · Producto

### Conceptos

| Concepto | Qué es |
| --- | --- |
| Perfil | El markdown que hoy guarda `save_profile`: estrategia, reglas y hechos del usuario |
| Regla | Una regla del perfil como dato: id, tipo, texto original y parámetros |
| Tipo | Qué clase de regla es. Accionables: `trim`, `exit`, `capacity`, `runway`, `exclusion`. Informativas (solo texto): `screen`, `principle`, `process` |

Tipos que usa hoy el Book (schema 1):

| Tipo | Parámetros |
| --- | --- |
| `trim` | trigger, trimPct |
| `exit` | tickers, deadline, breakeven |
| `capacity` | monthly (aporte mensual total; el reparto por activo sale de los targets) |
| `runway` | months |
| `exclusion` | keywords, soft |
| `screen`, `principle`, `process` | solo texto |

### Reglas de negocio (borrador)

1. **R1 · Un solo origen.** Las reglas se guardan con el perfil, en el mismo `save_profile`. No hay otro lugar donde vivan.
2. **R2 · Las extrae el LLM, las confirma el usuario.** Al guardar el perfil, el LLM arma las reglas desde el markdown y se las muestra al usuario junto con el perfil. Nada se guarda sin su OK (igual que hoy el perfil).
3. **R3 · La API valida el formato.** Cada regla tiene id, tipo y texto. Un tipo conocido con parámetros faltantes o inválidos rechaza el guardado entero, con un error que dice qué regla y qué campo.
4. **R4 · `get_profile` devuelve las reglas** junto al markdown y la fecha de actualización.
5. **R5 · Compatibilidad.** Las reglas son opcionales: un perfil guardado sin reglas sigue siendo válido, y `get_profile` devuelve la lista vacía.
6. **R6 · Tipo desconocido.** Una regla de un tipo que la API no conoce no traba el guardado: se guarda como informativa (solo texto) y la respuesta avisa que todavía no tiene chequeo automático.
7. **R7 · Ids estables.** Al volver a guardar el perfil, una regla que no cambió de sentido conserva su id, para que lo que el Book guarda por regla (por ejemplo, un aviso descartado) no se pierda.

### Contrato con los clientes

| Tool | Cambio |
| --- | --- |
| `save_profile` | Acepta `rules` opcional: lista de `{id, type, text, ...params}` |
| `get_profile` | Devuelve `rules` y `updatedAt` |

### Fases

| Fase | Entrega | Hecho cuando |
| --- | --- | --- |
| 1 · Reglas en el perfil | R1–R7 | El Book lee las reglas de `get_profile` y se borra su copia en `profilerules` |

### Criterios de aceptación

_Fixtures sintéticos (repo público)._

- [ ] **AC-PRR-1** · Se guarda un perfil con 3 reglas: `trim` (trigger +50%, trimPct 25), `exit` (tickers [AAA], deadline 2027-03-31) y `capacity` (monthly 1.500) → `get_profile` devuelve las mismas 3 reglas y el `updatedAt` del guardado. *(R1, R4)*
- [ ] **AC-PRR-2** · Un `trim` sin trimPct → el guardado se rechaza entero, el error nombra el id de la regla y el campo, y el perfil anterior queda igual. *(R3)*
- [ ] **AC-PRR-3** · Un perfil guardado sin `rules` es válido y `get_profile` devuelve `rules: []`. *(R5)*
- [ ] **AC-PRR-4** · Una regla de tipo `quarterly-review` → se guarda como informativa con su texto y la respuesta incluye el aviso. *(R6)*
- [ ] **AC-PRR-5** · La descripción de `save_profile` le indica al LLM que muestre las reglas junto al perfil antes de guardar y que reuse los ids de las reglas que no cambiaron. *(R2, R7)*

### Decisiones

| Fecha | Decisión | Por qué |
| --- | --- | --- |
| 2026-12-13 | Sin tipo `allocation`: los pesos salen de `get_targets` | Una sola fuente de verdad (Brian, H1) |
| 2026-12-14 | Sin tipo `dca`: aporte por activo = `capacity` × target % | Si cambian los targets, cambia el DCA; una sola fuente (Brian, H2) |
| 2026-12-14 | Tipo desconocido se guarda como informativo y se avisa | No trabar el guardado del perfil (Brian, H3) |

### Hallazgos de la review (2026-12-13)

- **H1 · `allocation` duplica los targets.** ✓ Resuelto 2026-12-13 (Brian): una sola fuente de verdad. `allocation` no es un tipo de regla; los pesos objetivo se leen de `get_targets`.
- **H2 · `dca` y el plan DCA.** ✓ Resuelto 2026-12-14 (Brian): no hay regla `dca`. El aporte por activo se deduce: aporte mensual total (`capacity`) × target % de `get_targets`. Si cambian los targets, cambia el DCA solo; una sola fuente.
- **H3 · Tipo desconocido.** ✓ Resuelto 2026-12-14 (Brian): se guarda como informativo y se avisa (R6).
- **H4 · Ids estables.** ✓ Resuelto: el LLM reusa el id de una regla que no cambió de sentido (R7).
- **H5 · Evaluar las reglas.** Que la API calcule cuándo dispara una regla (por ejemplo, un `trim` a +50%) es el paso siguiente de "Actionable rules". Queda fuera de esta feature.

**Gate → Definition of Ready:** cumplida (2026-12-14).

---

## 3 · Tech

Pendiente del agente. Insumo: tamaño estimado chico (un campo JSON en `investor_profiles` y validación del schema por tipo).

---

## 4 · Estado

| Fase | Estado | PR |
| --- | --- | --- |
| 1 · Reglas en el perfil | Ready | — |
