# <Feature>

<fecha> · @Brian · **Estado:** Borrador | Ready | Tech aprobada | En construcción | Hecha

> Una feature = un archivo. Se llena de arriba hacia abajo y cada nivel tiene un gate antes de pasar al siguiente.
> Cuando la feature está hecha, las reglas vigentes pasan a `.ai/features/<feature>.md` (as-built) y este archivo queda como historial.

---

## 1 · Negocio
_La escribe Brian. Media página._

- **Problema:** qué duele hoy.
- **Por qué ahora:**
- **Resultado esperado:** cómo sé que funcionó, contado desde afuera.
- **Qué parte del north star sirve:**
- **Entra / no entra:**
- **Prioridad:**

**Gate → ¿vale la pena?** Sí / No (fecha)

---

## 2 · Producto
_Brian + Claude (thread de producto). Sin nombres de clases ni columnas: eso es Tech._

### Conceptos
| Concepto | Qué es |
| --- | --- |

### Reglas de negocio
1. **R1 · …**

### Flujos
Diagramas mermaid, a nivel actor → sistema → resultado.

### Contrato con los clientes
Qué cambia de cara al LLM (tools MCP) y qué puede mostrar el dashboard.

| Tool | Cambio |
| --- | --- |

### Fases
| Fase | Entrega | Hecho cuando |
| --- | --- | --- |

### Criterios de aceptación
- [ ] **AC-<CODE>-1** · … (con números concretos; cubre R…)

### Decisiones
| Fecha | Decisión | Por qué |
| --- | --- | --- |

**Gate → Definition of Ready**
- [ ] Cero preguntas abiertas
- [ ] Cada regla tiene al menos un AC que la prueba
- [ ] Cada fase tiene "hecho cuando"

---

## 3 · Tech
_La escribe el agente de babylon-api a partir de la sección 2. Brian la aprueba._

- **Modelo de datos y migraciones** (siguiendo `.ai/data-model.md`)
- **Servicios e interfaces**
- **Payloads por tool / endpoint**
- **Plan de tests:** tabla AC → test(s)
- **Riesgos y rollback**
- **Orden de PRs**

**Gate → Tech aprobada** (fecha)

---

## 4 · Estado
| Fase | Estado | PR |
| --- | --- | --- |
