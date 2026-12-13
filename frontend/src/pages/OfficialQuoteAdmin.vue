<script setup lang="ts">
import { onMounted, ref } from 'vue'
import SiteHeader from '../components/SiteHeader.vue'
import SiteFooter from '../components/SiteFooter.vue'
import FieldDropdown from '../components/FieldDropdown.vue'
import { refreshSession } from '../services/auth'
const props = withDefaults(defineProps<{ embedded?: boolean }>(), { embedded: false })
const emit = defineEmits<{ (event: 'total-change', total: number): void }>()
type Row = { id:string;customerName:string;mode:string;shipmentType:string;originName:string;destinationName:string;status:string;authorization:string;createdAtUtc:string }
type ArchivedRow = {id:string;customerName:string;shipmentType:string;status:string;authorization:string;createdAtUtc:string;archivedAtUtc:string}
type Detail = {id:string;customerName:string;mode:string;shipmentType:string;status:string;authorization:string;dholeDispatchState:string;dholePriority:string|null;dholeReceiptCandidate?:string|null;dholeVerifiedReference?:string|null;dholeVerifiedAtUtc?:string|null;dholeConfirmationEmailState?:string|null;createdAtUtc:string;form:Record<string,unknown>;history:{action:string;comment:string|null;createdAtUtc:string}[]}
const rows=ref<Row[]>([])
const detail=ref<Detail|null>(null)
const permissions=ref({canView:false,canViewDetail:false,canViewArchived:false,canEdit:false,canArchive:false,canPurge:false,canManage:false,canAuthorize:false,dholeApprovalQueueEnabled:false,dholeDirectOutboxEnabled:false})
const state=ref('Received')
const comment=ref('')
const dholePriority=ref('Green')
const priorityOptions=[
  {value:'Green',label:'Verde · Regular (72 h)'},
  {value:'Yellow',label:'Amarillo · Prioritaria (48 h)'},
  {value:'Red',label:'Rojo · Urgente (24 h)'}
]
const busy=ref(false)
const error=ref('')
const notice=ref('')
const page=ref(1)
const total=ref(0)
const showArchived=ref(false)
const archivedRows=ref<ArchivedRow[]>([])
const archivedPage=ref(1)
const archivedTotal=ref(0)
const archivedCanPurge=ref(false)
const statuses=[['Received','Recibida'],['InReview','En revisión'],['AwaitingInformation','Pendiente de información'],['Closed','Cerrada'],['Cancelled','Cancelada']]
function msg(e:unknown){return e instanceof Error ? e.message : 'Error inesperado.'}
async function api<T>(url:string, init:RequestInit={}):Promise<T>{
  const r=await fetch(url,{...init,credentials:'same-origin',cache:'no-store',headers:{Accept:'application/json',...(init.headers??{})}})
  const data=await r.json().catch(()=>({})) as Record<string,unknown>
  if(!r.ok) throw new Error(typeof data.error==='string'?data.error:'HTTP '+r.status)
  return data as T
}
async function load(){if(!permissions.value.canView)return;busy.value=true;error.value='';try{
  const r=await api<{items:Row[];total:number}>('/api/admin/quotes/official?page='+page.value)
  rows.value=r.items;total.value=r.total;emit('total-change',r.total)
}catch(e){error.value=msg(e)}finally{busy.value=false}}
async function open(id:string){if(!permissions.value.canViewDetail)return;error.value='';detail.value=null;try{
  const r=await api<Detail>('/api/admin/quotes/official/'+id);detail.value=r;state.value=r.status;comment.value='';dholePriority.value=r.dholePriority||'Green'
}catch(e){error.value=msg(e)}}
async function review(){
  if(!detail.value||!permissions.value.canEdit||busy.value)return
  if(state.value==='Cancelled' && !comment.value.trim()){
    error.value='Para cancelar la solicitud, indicá el motivo en el comentario interno.'
    return
  }
  if(state.value==='Cancelled' &&
    !window.confirm('¿Cancelar esta solicitud en Castro Fallas? Esta acción no cancela operaciones en Dhole/Pricing y no puede revertirse desde el panel.'))return
  busy.value=true;error.value='';notice.value=''
  try{
  await api('/api/admin/quotes/official/'+detail.value.id+'/review',{method:'PUT',headers:{'Content-Type':'application/json'},body:JSON.stringify({status:state.value,comment:comment.value||null})})
  notice.value='Revisión guardada.';const id=detail.value.id;await load();await open(id)
}catch(e){error.value=msg(e)}finally{busy.value=false}}
async function decide(choice:'Authorized'|'Rejected'){if(!detail.value||!permissions.value.canAuthorize||busy.value)return;busy.value=true;error.value='';notice.value='';try{
  const selected=choice==='Authorized' && permissions.value.dholeApprovalQueueEnabled ? '&priority='+encodeURIComponent(dholePriority.value) : ''
  await api('/api/admin/quotes/official/'+detail.value.id+'/authorization?decision='+choice+selected,{method:'PUT'})
  notice.value=choice==='Authorized'
    ? (permissions.value.dholeApprovalQueueEnabled ? 'Autorizada y registrada para integración. Todavía no enviada a Dhole.' : 'Autorizada internamente. No se ha enviado a Dhole.')
    : 'Autorización rechazada.'
  const id=detail.value.id;await load();await open(id)
}catch(e){error.value=msg(e)}finally{busy.value=false}}
// Archive hides only terminal work from the inbox. The DB keeps the original
// quote and audit history; Dhole-linked requests are always protected.
async function removeSelected(){
  if(!detail.value || !permissions.value.canArchive || busy.value)return
  const id=detail.value.id
  const name=detail.value.customerName
  if(!window.confirm('¿Archivar la solicitud de '+name+'?\n\nSe ocultará de la bandeja activa, pero la solicitud y el historial quedan guardados para auditoría. No cancela operaciones de Dhole. Para restaurarla se requiere intervención administrativa.'))return
  busy.value=true;error.value='';notice.value=''
  try{
    await api('/api/admin/quotes/official/'+id,{method:'DELETE'})
    detail.value=null
    // Reload in the same page unless removing the last row on that page.
    if(rows.value.length===1 && page.value>1)page.value--
    await load()
    notice.value='Solicitud archivada y retirada de la bandeja activa. Su historial se conserva para auditoría.'
  }catch(e){error.value=msg(e)}finally{busy.value=false}
}
async function loadArchived(){
  if(!permissions.value.canViewArchived)return
  busy.value=true;error.value=''
  try{
    const response=await api<{items:ArchivedRow[];total:number;canPurge:boolean}>(
      '/api/admin/quotes/official/archived?page='+archivedPage.value)
    archivedRows.value=response.items
    archivedTotal.value=response.total
    archivedCanPurge.value=response.canPurge
  }catch(e){error.value=msg(e)}finally{busy.value=false}
}
async function toggleArchived(){
  if(!permissions.value.canViewArchived)return
  showArchived.value=!showArchived.value
  if(showArchived.value)await loadArchived()
}
function purgeAllowed(item:ArchivedRow):boolean {
  return archivedCanPurge.value && item.archivedAtUtc !== null
}
async function purgeArchived(item:ArchivedRow){
  if(!purgeAllowed(item) || busy.value)return
  await purgeQuote(item.id, true)
}
async function purgeSelected(){
  if(!detail.value || detail.value.status!=='Cancelled' ||
    !permissions.value.canPurge || busy.value)return
  await purgeQuote(detail.value.id, false)
}
async function purgeQuote(id:string, fromArchive:boolean){
  if(busy.value)return
  const motive=window.prompt(
    'Eliminación IRREVERSIBLE de la solicitud '+id+
    '.\\nMotivo: escribí PRUEBA o DEFECTUOSA')
  if(motive===null)return
  const reason=motive.trim().toUpperCase()==='PRUEBA' ? 'Prueba' :
    motive.trim().toUpperCase()==='DEFECTUOSA' ? 'Defectuosa' : null
  if(!reason){error.value='Indicá PRUEBA o DEFECTUOSA para eliminar.';return}
  if(!window.confirm(
    '¿Eliminar definitivamente esta cotización?\n\n'+
    'Se borrarán sus datos y su historial de la base de datos. '+
    'No hay recuperación desde el panel.\n\n'+
    'Las solicitudes relacionadas con Dhole están protegidas y no se pueden borrar.'
  ))return
  busy.value=true;error.value='';notice.value=''
  try{
    await api('/api/admin/quotes/official/'+(fromArchive?'archived/'+id:id+'/purge'),{
      method:'DELETE',
      headers:{'Content-Type':'application/json'},
      body:JSON.stringify({reason})
    })
    if(fromArchive){
      if(archivedRows.value.length===1 && archivedPage.value>1)archivedPage.value--
      await loadArchived()
    } else {
      detail.value=null
      if(rows.value.length===1 && page.value>1)page.value--
      await load()
    }
    notice.value='Solicitud eliminada definitivamente. Solo queda la constancia administrativa mínima.'
  }catch(e){error.value=msg(e)}finally{busy.value=false}
}
onMounted(async()=>{const user=await refreshSession();if(user?.role!=='administrador'){error.value='Requiere sesión de administrador.';return}
  try {
    permissions.value = await api('/api/admin/quotes/official/permissions/me')
    if (permissions.value.canView) await load()
    if (!permissions.value.canView && permissions.value.canViewArchived) {
      showArchived.value = true
      await loadArchived()
    }
    const selected = new URLSearchParams(window.location.search).get('quote') || ''
    if (permissions.value.canViewDetail && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(selected))
      await open(selected)
  } catch(e) { error.value = msg(e) }
})

const statusNames: Record<string, string> = {
  Received: 'Recibida', InReview: 'En revisión', AwaitingInformation: 'Pendiente de información', Closed: 'Cerrada', Cancelled: 'Cancelada'
}
const decisionNames: Record<string, string> = {
  Pending: 'Pendiente', Authorized: 'Autorizada', Rejected: 'Rechazada'
}
const dispatchNames: Record<string, string> = {
  Disabled: 'Integración de envío no habilitada', NotStaged: 'Sin registro de envío',
  AwaitingConnector: 'Aprobada; pendiente de integración con Dhole',
  PendingDispatch: 'Guardada; pendiente de procesamiento de envío',
  InFlight: 'Intento de envío iniciado; recepción aún no verificada',
  HttpAcceptedUnverified: 'HTTP aceptado; pendiente de comprobar en Pricing',
  AcceptedByProvider: 'Solicitud aceptada por la API de creación; sin verificación GET independiente',
  Unconfirmed: 'Resultado de entrega incierto; requiere revisión',
  Rejected: 'Dhole rechazó la solicitud',
  Confirmed: 'Creación confirmada en Dhole',
  Pending: 'Pendiente de transmisión', Sending: 'En proceso de envío',
  Sent: 'Confirmada por Dhole', Failed: 'No se pudo preparar el envío; requiere revisión'
}
const fieldNames: Record<string, string> = {
  mode:'Modalidad', shipmentType:'Tipo de embarque', originLocationId:'Origen (referencia)', destinationLocationId:'Destino (referencia)',
  podLocationId:'POD (referencia)', contactName:'Contacto', contactEmail:'Correo', contactPhone:'Teléfono',
  incoterm:'Incoterm', cargoReadyDate:'Fecha de carga lista', services:'Servicios solicitados',
  equipment:'Equipos', packages:'Bultos', cargoDescription:'Descripción de la carga',
  cabysCode:'Código CABYS', cargoValue:'Valor declarado', declaredWeight:'Peso declarado',
  declaredPackages:'Bultos declarados', observations:'Observaciones', cargoFlags:'Características de carga',
  exwCargoStatus:'Condición EXW', exwPickupAddress:'Dirección de recolección EXW',
  destinationHandling:'Manejo en destino', dimensionUnit:'Unidad de dimensiones', weightUnit:'Unidad de peso'
}
function readableField(key: string): string { return fieldNames[key] ?? key }
function readableValue(value: unknown): string {
  if (value === null || value === undefined || value === '') return 'No indicado'
  if (Array.isArray(value)) {
    if (!value.length) return 'No aplica'
    return value.map((item, index) => {
      if (item !== null && typeof item === 'object') {
        const fields = Object.entries(item as Record<string, unknown>)
          .map(([key, entry]) => {
            if (key === 'unitWeightsKg' && Array.isArray(entry)) return 'Pesos individuales (kg): ' + entry.join(', ')
            return readableField(key) + ': ' + String(entry ?? 'No indicado')
          })
        return 'Línea ' + (index + 1) + ': ' + fields.join(' · ')
      }
      return String(item)
    }).join('\n')
  }
  return typeof value === 'object' ? JSON.stringify(value) : String(value)
}
function displayDate(iso: string): string { return new Date(iso).toLocaleString('es-CR') }
</script>
<template>
  <div :class="props.embedded ? 'off-admin off-admin--embedded' : 'app-site off-admin'">
    <section v-if="!props.embedded" class="off-admin-hero">
      <SiteHeader active="administracion" overlay />
      <div class="container off-admin-hero__copy">
        <p class="off-admin-eyebrow"><span class="off-admin-dash" aria-hidden="true"></span> CASTRO FALLAS · PANEL DE CONTROL</p>
        <h1>Solicitudes oficiales</h1>
        <p>Consultá y gestioná las solicitudes de tus clientes desde un solo lugar.</p>
      </div>
    </section>
    <div class="off-admin-shell">
      <div v-if="!props.embedded" class="off-admin-toolbar">
        <a href="/administracion" class="off-admin-back">← Volver a administración</a>
        <span class="off-admin-context">OPERACIONES · COTIZACIONES</span>
      </div>
      <p v-if="error" class="off-admin-alert" role="alert">{{error}}</p>
      <p v-if="notice" class="off-admin-ok" role="status">{{notice}}</p>
      <section v-if="!permissions.canView && !permissions.canViewArchived && !permissions.canViewDetail" class="off-admin-card off-admin-empty">
        <h2>Acceso pendiente</h2>
        <p>Para consultar solicitudes necesitás una cuenta administrativa activa.</p>
      </section>
      <div v-else-if="permissions.canView || permissions.canViewDetail" class="off-admin-grid">
        <section v-if="permissions.canView" class="off-admin-card" aria-label="Lista de solicitudes">
          <div class="off-admin-card-heading">
            <div>
              <p class="off-admin-card-eyebrow">BANDEJA DE ENTRADA</p>
              <h2>Solicitudes <span class="off-admin-counter">{{total}}</span></h2>
            </div>
            <div class="off-admin-actions">
              <button v-if="permissions.canViewArchived" type="button" class="off-admin-button"
                :disabled="busy" @click="toggleArchived">{{showArchived ? 'Ocultar archivadas' : 'Ver archivadas'}}</button>
              <button type="button" class="off-admin-button" :disabled="busy" @click="load">Actualizar</button>
            </div>
          </div>
          <p v-if="rows.length===0" class="off-admin-muted off-admin-empty-message">Todavía no hay solicitudes oficiales.</p>
          <div class="off-admin-list">
            <button v-for="item in rows" :key="item.id" type="button" class="off-admin-item"
              :class="{ 'is-selected': detail?.id === item.id }"
              :aria-pressed="detail?.id === item.id" :disabled="!permissions.canViewDetail" @click="open(item.id)">
              <span class="off-admin-item-top">
                <strong>{{item.customerName}}</strong>
                <span class="off-admin-type">{{item.mode}} · {{item.shipmentType}}</span>
              </span>
              <span class="off-admin-route">{{item.originName}} → {{item.destinationName}}</span>
              <span class="off-admin-item-bottom">
                <span class="off-admin-status">{{statusNames[item.status] ?? item.status}}</span>
                <span v-if="!permissions.dholeDirectOutboxEnabled" class="off-admin-approval">{{decisionNames[item.authorization] ?? item.authorization}}</span>
              </span>
            </button>
          </div>
          <div class="off-admin-pagination">
            <button class="off-admin-button" type="button" :disabled="page<=1||busy" @click="page--;load()">Anterior</button>
            <span>Página {{page}}</span>
            <button class="off-admin-button" type="button" :disabled="page*20>=total||busy" @click="page++;load()">Siguiente</button>
          </div>
        </section>
        <section v-if="permissions.canViewDetail" class="off-admin-card off-admin-detail" aria-label="Detalle de la solicitud">
          <template v-if="detail">
            <div class="off-admin-card-heading">
              <div>
                <p class="off-admin-card-eyebrow">{{detail.mode}} · {{detail.shipmentType}}</p>
                <h2>{{detail.customerName}}</h2>
                <p class="off-admin-muted off-admin-reference">Referencia: {{detail.id}}</p>
              </div>
              <div class="off-admin-actions">
                <button v-if="permissions.canArchive" type="button" class="off-admin-delete"
                  :disabled="busy || (detail.status!=='Closed' && detail.authorization!=='Rejected')"
                  :title="detail.status==='Closed' || detail.authorization==='Rejected'
                    ? 'Archivar una solicitud finalizada sin integración Dhole'
                    : 'Para archivar, primero cerrá o rechazá la solicitud'"
                  :aria-label="'Archivar cotización de '+detail.customerName" @click="removeSelected">Archivar</button>
                <button v-if="permissions.canPurge" type="button"
                  class="off-admin-delete off-admin-purge"
                  :disabled="busy || detail.status!=='Cancelled'"
                  :title="detail.status!=='Cancelled'
                    ? 'Primero cambiá el estado a Cancelada y guardá la revisión'
                    : 'Eliminación definitiva irreversible: no afecta registros de Dhole'"
                  :aria-label="'Eliminar definitivamente cotización de '+detail.customerName"
                  @click="purgeSelected">Eliminar de BD</button>
              </div>
            </div>
            <div class="off-admin-status-row">
              <span class="off-admin-status">{{statusNames[detail.status] ?? detail.status}}</span>
              <span v-if="!permissions.dholeDirectOutboxEnabled" class="off-admin-approval">{{decisionNames[detail.authorization] ?? detail.authorization}}</span>
              <span class="off-admin-muted">{{displayDate(detail.createdAtUtc)}}</span>
            </div>
            <section class="off-admin-auth" aria-label="Estado de integración con Dhole">
              <h3>Estado de Dhole</h3>
              <p>{{dispatchNames[detail.dholeDispatchState] ?? 'Estado de envío no disponible'}}</p>
              <p v-if="detail.dholePriority">Prioridad registrada: {{priorityOptions.find(item=>item.value===detail?.dholePriority)?.label ?? detail.dholePriority}}</p>
              <template v-if="detail.dholeDispatchState === 'Confirmed' || detail.dholeDispatchState === 'AcceptedByProvider'">
                <p v-if="detail.dholeDispatchState === 'AcceptedByProvider' && detail.dholeReceiptCandidate">UUID devuelto por la API de creación: {{detail.dholeReceiptCandidate}}. Verificación independiente pendiente.</p>
                <p v-if="detail.dholeVerifiedReference">Referencia verificada en Pricing: {{detail.dholeVerifiedReference}}</p>
                <p v-if="detail.dholeConfirmationEmailState === 'Accepted'">Correo de confirmación aceptado por Microsoft Graph.</p>
                <p v-else-if="detail.dholeConfirmationEmailState === 'NeedsReview' || detail.dholeConfirmationEmailState === 'Claimed'">Revisar estado del correo de confirmación. No reenviar automáticamente.</p>
                <p v-else-if="detail.dholeConfirmationEmailState === 'Pending'">Correo de confirmación pendiente.</p>
              </template>
              <p v-if="detail.dholeReceiptCandidate && (detail.dholeDispatchState === 'HttpAcceptedUnverified' || detail.dholeDispatchState === 'Unconfirmed')">Referencia recibida de Dhole (por verificar): {{detail.dholeReceiptCandidate}}</p>
               <p v-if="detail.dholeDispatchState === 'AwaitingConnector'">Se registró la aprobación en Castro Fallas. Todavía no se ha realizado ningún envío externo.</p>
              <p v-if="detail.dholeDispatchState === 'PendingDispatch'">La copia está guardada en Administración. El envío está pendiente y todavía no hay confirmación de Pricing.</p>
               <p v-if="detail.dholeDispatchState === 'InFlight'">Se inició un único intento de entrega. No lo reenvíes: si la respuesta se perdió, Pricing podría haber creado la solicitud.</p>
               <p v-if="detail.dholeDispatchState === 'HttpAcceptedUnverified'">La API aceptó la solicitud por HTTP, pero la creación todavía debe verificarse en Pricing. No la reenvíes.</p>
               <p v-if="detail.dholeDispatchState === 'Unconfirmed'">El resultado remoto es incierto. Verificá si la solicitud existe en Pricing antes de cualquier acción; no hay reintento automático.</p>
            </section>
            <h3>Información de la solicitud</h3>
            <dl class="off-admin-data">
              <div v-for="(value,key) in detail.form" :key="String(key)">
                <dt>{{readableField(String(key))}}</dt>
                <dd>{{readableValue(value)}}</dd>
              </div>
            </dl>
            <form v-if="permissions.canEdit && detail.status!=='Cancelled'" class="off-admin-form" @submit.prevent="review">
              <h3>Revisión administrativa</h3>
              <div class="off-admin-select-field">
                <label>Estado de la solicitud</label>
                <FieldDropdown v-model="state" aria-label="Estado de la solicitud"
                  :options="statuses.map(s => ({value:s[0], label:s[1]}))" />
              </div>
              <label>Comentario interno
                <textarea v-model="comment" maxlength="2000" rows="3" placeholder="Agregá un comentario para el historial"></textarea>
              </label>
              <button type="submit" class="off-admin-primary" :disabled="busy">Guardar revisión</button>
            </form>
            <section v-if="permissions.canAuthorize && detail.authorization==='Pending' && detail.status!=='Cancelled' && !permissions.dholeDirectOutboxEnabled" class="off-admin-auth">
              <h3>Autorización especial</h3>
              <p>{{ permissions.dholeApprovalQueueEnabled
                ? 'Autorizar crea un registro local pendiente de integración. Todavía no envía a Dhole.'
                : 'Autorizar no envía la solicitud a Dhole.' }}</p>
              <div v-if="permissions.dholeApprovalQueueEnabled" class="off-admin-select-field">
                <label>Prioridad para Pricing</label>
                <FieldDropdown v-model="dholePriority" aria-label="Prioridad para Pricing"
                  :options="priorityOptions" />
                <p class="off-admin-muted">Verde es la prioridad inicial. Solo quien autoriza puede cambiarla; no es una promesa de entrega al cliente.</p>
              </div>
              <div class="off-admin-actions">
                <button type="button" class="off-admin-primary" :disabled="busy" @click="decide('Authorized')">Autorizar para Dhole</button>
                <button type="button" class="off-admin-button" :disabled="busy" @click="decide('Rejected')">Rechazar</button>
              </div>
            </section>
            <div class="off-admin-history">
              <h3>Historial</h3>
              <p v-if="!detail.history.length" class="off-admin-muted">Sin cambios registrados todavía.</p>
              <article v-for="(event,i) in detail.history" :key="i" class="off-admin-event">
                <strong>{{event.action}}</strong>
                <small>{{displayDate(event.createdAtUtc)}}</small>
                <p v-if="event.comment">{{event.comment}}</p>
              </article>
            </div>
          </template>
          <div v-else class="off-admin-empty">
            <p class="off-admin-card-eyebrow">DETALLE</p>
            <h2>Seleccioná una solicitud</h2>
            <p>Elegí una solicitud de la lista para revisar su información, estado e historial.</p>
          </div>
        </section>
      </div>
      <section v-if="showArchived && permissions.canViewArchived" class="off-admin-card off-admin-archived" aria-label="Cotizaciones archivadas">
        <div class="off-admin-card-heading">
          <div>
            <p class="off-admin-card-eyebrow">ARCHIVO ADMINISTRATIVO</p>
            <h2>Archivadas <span class="off-admin-counter">{{archivedTotal}}</span></h2>
          </div>
          <button type="button" class="off-admin-button" :disabled="busy" @click="loadArchived">Actualizar archivo</button>
        </div>
        <p class="off-admin-muted">
          Las solicitudes archivadas y finalizadas sin registros de Dhole pueden eliminarse
          sin esperar 24 horas. También podés eliminar directamente desde el detalle una solicitud
          que haya sido cancelada. Si existe una clave de reintento, se conserva su identificador
          aleatorio para impedir duplicaciones.
          Se eliminan la solicitud y su historial, conservando una constancia mínima.
          No afecta las cotizaciones de Pricing.
        </p>
        <p v-if="!archivedRows.length" class="off-admin-muted">No hay cotizaciones archivadas en esta página.</p>
        <div class="off-admin-archived-list">
          <article v-for="item in archivedRows" :key="item.id" class="off-admin-archived-item">
            <div>
              <strong>{{item.customerName}}</strong>
              <p class="off-admin-muted">Referencia: {{item.id}}</p>
              <p class="off-admin-muted">{{item.shipmentType}} · Archivada: {{displayDate(item.archivedAtUtc)}}</p>
            </div>
            <div class="off-admin-actions">
              <button v-if="archivedCanPurge" type="button" class="off-admin-delete"
                :disabled="busy || !purgeAllowed(item)"
                :aria-label="'Eliminar definitivamente cotización '+item.id"
                @click="purgeArchived(item)">Eliminar de BD</button>
            </div>
          </article>
        </div>
        <div class="off-admin-pagination">
          <button type="button" class="off-admin-button" :disabled="archivedPage<=1||busy"
            @click="archivedPage--;loadArchived()">Anterior</button>
          <span>Página {{archivedPage}}</span>
          <button type="button" class="off-admin-button" :disabled="archivedPage*20>=archivedTotal||busy"
            @click="archivedPage++;loadArchived()">Siguiente</button>
        </div>
      </section>
    </div>
    <SiteFooter v-if="!props.embedded" />
  </div>
</template>
<style scoped>
/* Identidad del panel de administración existente, aislada en Cotizaciones Oficiales. */
.off-admin--embedded { min-height: 0; background: transparent !important; }
.off-admin--embedded .off-admin-shell { width: 100%; margin: 0; padding: 0 0 28px; }
:global(html.theme-dark) .off-admin--embedded { background: transparent !important; }
.off-admin {
  --oq-ink: #20242b;
  --oq-muted: #65707c;
  --oq-bg: #fff8f8;
  --oq-surface: #ffffff;
  --oq-line: #ded9dc;
  --oq-field: #f5f5f7;
  --oq-input: #ffffff;
  --oq-input-border: #d6d2d8;
  --oq-accent: #b20c2a;
  --oq-glow: rgba(214, 14, 52, .18);
  min-height: 100vh;
  background: var(--oq-bg);
  color: var(--oq-ink);
}
:global(html.theme-dark) .off-admin {
  --oq-ink: #ffffff;
  --oq-muted: #c4c5cf;
  --oq-bg: #171316;
  --oq-surface: #211b20;
  --oq-line: #565057;
  --oq-field: #121a30;
  --oq-input: #121a30;
  --oq-input-border: #3b465f;
  --oq-accent: #ef233c;
  --oq-glow: rgba(214, 14, 52, .37);
  background: var(--oq-bg) !important;
  color: var(--oq-ink) !important;
  color-scheme: dark;
}
.off-admin-hero { position: relative; min-height: 330px; color: #fff; background: transparent; }
.off-admin-hero::before {
  content: ""; position: absolute; z-index: 0; inset: 0;
  background: linear-gradient(105deg, rgba(165,11,41,.94), rgba(113,13,36,.82) 47%, rgba(35,21,29,.94));
  -webkit-mask-image: linear-gradient(180deg,#000 0%,#000 42%,rgba(0,0,0,.82) 62%,rgba(0,0,0,.42) 82%,transparent 100%);
  mask-image: linear-gradient(180deg,#000 0%,#000 42%,rgba(0,0,0,.82) 62%,rgba(0,0,0,.42) 82%,transparent 100%);
  pointer-events: none;
}
.off-admin-hero__copy {
  position: relative; z-index: 1;
  padding-top: 92px; padding-bottom: 56px;
  color: #fff;
}
.off-admin-eyebrow { display: flex; align-items: center; gap: 10px; font-size: 11px; font-weight: 850; letter-spacing: .13em; }
.off-admin-dash { display:inline-block; flex-shrink: 0; width: 24px; height: 2px; background: currentColor; }
.off-admin-hero__copy h1 {
  color: #fff; margin: 16px 0 0; font-family: "Arial Black", system-ui, sans-serif;
  font-size: clamp(38px, 5.7vw, 64px); line-height: 1.1; letter-spacing: -.055em;
}
.off-admin-hero__copy > p:last-child { margin: 16px 0 0; max-width: 750px; color: rgba(255,255,255,.9); font-size: 15px; line-height: 1.6; }
.off-admin-shell { position: relative; width:min(1280px,calc(100% - 64px)); margin: 0 auto; padding: 18px 0 90px; }
.off-admin-toolbar { display:flex; align-items:center; justify-content:space-between; gap: 15px; flex-wrap:wrap; margin-bottom: 16px; }
.off-admin-back { color: var(--oq-accent); font-size: 13px; font-weight: 800; text-decoration:none; }
.off-admin-back:hover { text-decoration:underline; }
.off-admin-context { color:var(--oq-muted); font-size:10px; font-weight:850; letter-spacing:.13em; }
.off-admin-grid { display:grid; grid-template-columns:minmax(295px,.83fr) minmax(0,1.17fr); gap: 24px; align-items:start; }
.off-admin-card {
  position: relative; isolation: isolate; overflow: hidden; min-width:0;
  padding: clamp(21px,2.7vw,32px); border: 1px solid var(--oq-line); border-radius:24px;
  background: var(--oq-surface); color: var(--oq-ink);
  box-shadow: none;
}
.off-admin-card::before {
  content:""; position:absolute; z-index:0; top:-55%;bottom:-55%;left:-25%;width:60%;
  border-radius:50%;
  background:radial-gradient(ellipse at center,var(--oq-glow) 0%,rgba(178,11,45,.10) 38%, transparent 76%);
  pointer-events:none;
  animation: off-admin-red-wave 9s ease-in-out infinite alternate;
}
.off-admin-card > * { position:relative; z-index:1; }
.off-admin-card-heading { display:flex;align-items:flex-start;justify-content:space-between;gap:14px;flex-wrap:wrap; padding-bottom:18px; margin-bottom:18px;border-bottom:1px solid var(--oq-line); }
.off-admin-card h2 {
  color:var(--oq-ink); font-family:"Arial Black",system-ui,sans-serif;
  font-size:clamp(22px,2.6vw,30px); line-height:1.15;letter-spacing:-.045em; overflow-wrap:anywhere; margin:0;
}
.off-admin-card h3 { color:var(--oq-ink); font-size:17px; margin:26px 0 16px; }
.off-admin-card-eyebrow { color:var(--oq-accent);font-size:10px;font-weight:900;letter-spacing:.13em;margin:0 0 8px; }
.off-admin-counter {display:inline-grid;place-items:center;min-width:31px;min-height:27px;padding:0 7px;border:1px solid var(--oq-line);border-radius:99px;font-family:system-ui,sans-serif;font-size:13px;font-weight:850;vertical-align:middle;}
.off-admin-muted { color:var(--oq-muted);font-size:12px;line-height:1.6;overflow-wrap:anywhere; }
.off-admin-reference { margin:8px 0 0; }
.off-admin-list { display:grid;gap:11px; }
.off-admin-item {
  display:grid;gap:10px;width:100%;padding:16px;text-align:left;
  border:1px solid var(--oq-line);border-radius:14px;
  background:var(--oq-input);color:var(--oq-ink);cursor:pointer;
  transition:border-color .2s,background-color .2s;
}
.off-admin-item:hover, .off-admin-item.is-selected { border-color:var(--oq-accent);background:color-mix(in srgb,var(--oq-accent) 8%,var(--oq-surface)); }
.off-admin-item-top { display:flex;align-items:baseline;justify-content:space-between;gap:8px;flex-wrap:wrap; }
.off-admin-item strong {font-size:14px;line-height:1.4;color:var(--oq-ink);}
.off-admin-type {color:var(--oq-muted);font-size:11px;font-weight:800;}
.off-admin-route {color:var(--oq-muted);font-size:12px;line-height:1.5;overflow-wrap:anywhere;}
.off-admin-item-bottom {display:flex;gap:8px;flex-wrap:wrap;align-items:center;}
.off-admin-status,.off-admin-approval {display:inline-flex;align-items:center;max-width:100%;border-radius:99px;padding:5px 10px;font-size:11px;font-weight:800;line-height:1.3;}
.off-admin-status {background:color-mix(in srgb,var(--oq-accent) 13%,var(--oq-surface));color:var(--oq-ink);}
.off-admin-approval {background:var(--oq-field);border:1px solid var(--oq-line);color:var(--oq-ink);}
.off-admin-pagination { display:flex;align-items:center;justify-content:space-between;gap:8px;flex-wrap:wrap;margin-top:22px;padding-top:18px;border-top:1px solid var(--oq-line);font-size:12px;color:var(--oq-muted); }
.off-admin-button,.off-admin-primary {
  display:inline-flex;align-items:center;justify-content:center;min-height:44px;
  padding:10px 17px;border-radius:11px;border:1px solid var(--oq-line);
  font:inherit;font-size:13px;font-weight:850;cursor:pointer;
}
.off-admin-button {background:var(--oq-input);color:var(--oq-ink);}
.off-admin-button:hover {border-color:var(--oq-accent);}
.off-admin-delete {
  display:inline-flex;align-items:center;justify-content:center;min-height:44px;
  padding:10px 17px;border-radius:11px;border:1px solid #b20c2a;
  background:transparent;color:#b20c2a;font:inherit;font-size:13px;font-weight:850;
  cursor:pointer;
}
.off-admin-delete:hover {background:rgba(178,12,42,.09);}
.off-admin-delete:disabled {opacity:.55;cursor:not-allowed;}
:global(html.theme-dark) .off-admin .off-admin-delete {color:#fff !important;border-color:#ef233c !important;background:#6c1730 !important;}
:global(html.theme-dark) .off-admin .off-admin-delete:hover {background:#91213c !important;}
.off-admin-primary {background:#b20c2a;border-color:#b20c2a;color:#fff!important;}
.off-admin-primary:hover {background:#ca1639;border-color:#ca1639;}
.off-admin-button:disabled,.off-admin-primary:disabled {opacity:.56;cursor:not-allowed;}
.off-admin-archived {margin-top:26px;}
.off-admin-archived-list {display:grid;gap:12px;margin-top:20px;}
.off-admin-archived-item {display:flex;justify-content:space-between;align-items:center;flex-wrap:wrap;gap:16px;padding:17px;border:1px solid var(--oq-line);border-radius:14px;background:var(--oq-input);}
.off-admin-archived-item strong {color:var(--oq-ink);font-size:14px;}
.off-admin-archived-item p {margin:6px 0 0;}
.off-admin-archived-item .off-admin-actions {display:flex;align-items:center;flex-wrap:wrap;gap:10px;}
.off-admin-status-row {display:flex;align-items:center;gap:10px;flex-wrap:wrap;padding-bottom:5px;}
.off-admin-data {display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:10px;margin:0;}
.off-admin-data > div {min-width:0;padding:13px 15px;border:1px solid var(--oq-line);border-radius:12px;background:var(--oq-field);}
.off-admin-data dt {font-size:11px;color:var(--oq-muted);font-weight:750;margin-bottom:8px;}
.off-admin-data dd {color:var(--oq-ink);margin:0;font-size:13px;line-height:1.6;white-space:pre-line;overflow-wrap:anywhere;}
.off-admin-form {display:grid;gap:15px;border-top:1px solid var(--oq-line);padding-top:16px;margin-top:30px;}
.off-admin-form h3 {margin:0 0 4px;}
.off-admin-form label {display:grid;gap:8px;color:var(--oq-ink);font-size:13px;font-weight:750;}
.off-admin-select-field {display:grid;gap:8px;min-width:0;}
.off-admin-select-field > label {color:var(--oq-ink);font-size:13px;font-weight:750;}
.off-admin-form :is(select,textarea) {
  width:100%;min-width:0;min-height:46px;padding:11px 14px;
  background:var(--oq-input);color:var(--oq-ink);
  border:1px solid var(--oq-input-border);border-radius:10px;font:inherit;font-size:14px;
}
.off-admin-form textarea {min-height:100px;resize:vertical;}
.off-admin-form textarea::placeholder {color:var(--oq-muted);opacity:1;}
.off-admin-form .off-admin-primary {justify-self:start;}
.off-admin-auth {padding:18px;margin-top:26px;border:1px solid var(--oq-line);border-left:3px solid #b20c2a;border-radius:13px;background:var(--oq-field);}
.off-admin-auth h3 {margin:0 0 8px;}
.off-admin-auth p {font-size:13px;color:var(--oq-muted);line-height:1.5;}
.off-admin-actions {display:flex;gap:10px;flex-wrap:wrap;}
.off-admin-history {margin-top:28px;padding-top:6px;border-top:1px solid var(--oq-line);}
.off-admin-event {border-top:1px solid var(--oq-line);padding:13px 0;display:grid;gap:5px;}
.off-admin-event small {font-size:11px;color:var(--oq-muted);}
.off-admin-event p {font-size:13px;overflow-wrap:anywhere;margin:0;}
.off-admin-empty {padding:25px 6px;color:var(--oq-ink);}
.off-admin-empty > p:not(.off-admin-card-eyebrow),.off-admin-empty-message {color:var(--oq-muted);line-height:1.7;}
.off-admin-alert,.off-admin-ok {padding:13px 17px;margin-bottom:20px;border-radius:11px;border:1px solid #b20c2a;background:var(--oq-field);color:var(--oq-ink);font-size:13px;}
.off-admin-ok {border-color:#528d64;}
:global(html.theme-dark) .off-admin .off-admin-card,
:global(html.theme-dark) .off-admin .off-admin-item,
:global(html.theme-dark) .off-admin .off-admin-data > div,
:global(html.theme-dark) .off-admin .off-admin-form :is(select,textarea),
:global(html.theme-dark) .off-admin .off-admin-button,
:global(html.theme-dark) .off-admin .off-admin-approval,
:global(html.theme-dark) .off-admin .off-admin-auth {
  /* Dark text is forced white globally, so every matching surface must stay dark. */
  color: #fff !important;
}
:global(html.theme-dark) .off-admin .off-admin-card {
  background-color:#211b20 !important;
  background-image:
    radial-gradient(ellipse 85% 150% at 6% 78%,rgba(145,9,43,.38) 0%,rgba(145,9,43,.14) 46%,transparent 80%),
    linear-gradient(110deg,#321d25 0%,#211b20 70%) !important;
}
:global(html.theme-dark) .off-admin .off-admin-item {background:#121a30 !important;border-color:#3b465f !important;}
:global(html.theme-dark) .off-admin .off-admin-item:is(:hover,.is-selected) {background:#30202c !important;border-color:#ef233c !important;}
:global(html.theme-dark) .off-admin .off-admin-data > div,
:global(html.theme-dark) .off-admin .off-admin-form :is(select,textarea),
:global(html.theme-dark) .off-admin .off-admin-button,
:global(html.theme-dark) .off-admin .off-admin-auth {background:#121a30 !important;border-color:#3b465f !important;}
:global(html.theme-dark) .off-admin .off-admin-approval {background:#29252f !important;border-color:#565057 !important;}
:global(html.theme-dark) .off-admin .off-admin-primary {background:#b20c2a !important;color:#fff !important;border-color:#b20c2a !important;}
:global(html.theme-dark) .off-admin .off-admin-primary:hover {background:#c91c40 !important;}
:global(html.theme-dark) .off-admin :is(.off-admin-muted,.off-admin-type,.off-admin-route,.off-admin-data dt,.off-admin-event small) {color:#c4c5cf !important;}
.off-admin :is(button,select,textarea,a):focus-visible {outline:3px solid #b20c2a;outline-offset:3px;}
@keyframes off-admin-red-wave {from{transform:translateX(0)}to{transform:translateX(133%)}}
@media (prefers-reduced-motion:reduce) {.off-admin-card::before{animation:none;transform:translateX(65%)}}
@media (max-width:900px) {.off-admin-grid{grid-template-columns:1fr;}.off-admin-hero{min-height:300px;}}
@media (max-width:650px) {.off-admin-shell{width:calc(100% - 32px);}.off-admin-hero__copy{padding-top:82px;padding-bottom:38px;}.off-admin-card{padding:20px 16px;border-radius:20px;}.off-admin-data{grid-template-columns:1fr;}.off-admin-toolbar{align-items:flex-start;}.off-admin-card-heading{align-items:flex-start;}.off-admin-card-heading .off-admin-button{flex-shrink:0;}}
</style>


<style>
/* Unscoped intentionally: Vue scoped :global rules were not winning against
   main's global html.theme-dark .app-site * { color: white!important }.
   Full selectors target only official quotes, never ContentManager itself. */
html.theme-dark .app-site .off-admin .off-admin-card,
html.theme-dark .app-site.off-admin .off-admin-card {
  background: radial-gradient(ellipse 85% 150% at 6% 78%,rgba(145,9,43,.3),transparent 78%),linear-gradient(110deg,#321d25,#211b20 70%) !important;
  color:#fff !important;
  border-color:#565057 !important;
}
html.theme-dark .app-site .off-admin .off-admin-item,
html.theme-dark .app-site.off-admin .off-admin-item {
  background:#121a30 !important; color:#fff !important;border-color:#3b465f !important;
}
html.theme-dark .app-site .off-admin .off-admin-item:is(:hover,.is-selected),
html.theme-dark .app-site.off-admin .off-admin-item:is(:hover,.is-selected) {
  background:#35212c !important;border-color:#ef233c !important;
}
html.theme-dark .app-site .off-admin .off-admin-data > div,
html.theme-dark .app-site.off-admin .off-admin-data > div,
html.theme-dark .app-site .off-admin .off-admin-form :is(select,textarea),
html.theme-dark .app-site.off-admin .off-admin-form :is(select,textarea),
html.theme-dark .app-site .off-admin .off-admin-button,
html.theme-dark .app-site.off-admin .off-admin-button,
html.theme-dark .app-site .off-admin .off-admin-auth,
html.theme-dark .app-site.off-admin .off-admin-auth {
  background:#121a30 !important; color:#fff !important;border-color:#3b465f !important;
}
html.theme-dark .app-site .off-admin :is(.off-admin-item strong,.off-admin-card h2,.off-admin-card h3,.off-admin-data dd),
html.theme-dark .app-site.off-admin :is(.off-admin-item strong,.off-admin-card h2,.off-admin-card h3,.off-admin-data dd) {color:#fff !important;}
html.theme-dark .app-site .off-admin :is(.off-admin-muted,.off-admin-type,.off-admin-route,.off-admin-data dt,.off-admin-event small),
html.theme-dark .app-site.off-admin :is(.off-admin-muted,.off-admin-type,.off-admin-route,.off-admin-data dt,.off-admin-event small) { color:#c4c5cf !important; }
html.theme-dark .app-site .off-admin .off-admin-primary,
html.theme-dark .app-site.off-admin .off-admin-primary {background:#b20c2a !important;color:#fff !important;border-color:#b20c2a !important;}
html.theme-dark .app-site .off-admin .off-admin-approval,
html.theme-dark .app-site.off-admin .off-admin-approval {background:#29252f !important;color:#fff !important;border-color:#565057 !important;}
html.theme-dark .app-site .off-admin .off-admin-status,
html.theme-dark .app-site.off-admin .off-admin-status {background:#3e2832 !important;color:#fff !important;}
html.theme-dark .app-site .off-admin .off-admin-card::before,
html.theme-dark .app-site.off-admin .off-admin-card::before {
  background:radial-gradient(ellipse at center,rgba(214,14,52,.22) 0%,rgba(178,11,45,.1) 45%,transparent 76%) !important;
  filter:none !important;
}

/* PR #94: azul uniforme para tarjetas e información de cotizaciones. */
/* Solo tema oscuro. Las solicitudes seleccionadas o bajo el cursor conservan
   su fondo rojizo; no se modifican estados, menús, bordes ni tipografía. */
html.theme-dark .app-site .off-admin .off-admin-item:not(.is-selected):not(:hover),
html.theme-dark .app-site.off-admin .off-admin-item:not(.is-selected):not(:hover),
html.theme-dark .app-site .off-admin .off-admin-data > div,
html.theme-dark .app-site.off-admin .off-admin-data > div,
html.theme-dark .app-site .off-admin .off-admin-button,
html.theme-dark .app-site.off-admin .off-admin-button {
  background-color:#060f21 !important;
}

/* Archived rows were introduced after the existing dark-theme overrides.
   Keep their background and text in the same readable navy palette as the
   active quote rows, including when embedded within ContentManager. The
   selectors are dark-only so the light theme remains unchanged. */
html.theme-dark .app-site .off-admin .off-admin-archived-item,
html.theme-dark .app-site.off-admin .off-admin-archived-item {
  background:#121a30 !important;
  border-color:#3b465f !important;
  color:#f6f7fc !important;
}
html.theme-dark .app-site .off-admin .off-admin-archived-item strong,
html.theme-dark .app-site.off-admin .off-admin-archived-item strong {
  color:#fff !important;
}
html.theme-dark .app-site .off-admin .off-admin-archived-item .off-admin-muted,
html.theme-dark .app-site.off-admin .off-admin-archived-item .off-admin-muted {
  color:#d2d6e2 !important;
}

/* Archive and review notices also belong to the dark surface palette.
   The global dark-theme text override turned a pale success box white on
   white. Scope these rules to both embedded and standalone official admin;
   leave light mode and all status messages unchanged. */
html.theme-dark .app-site .off-admin .off-admin-ok,
html.theme-dark .app-site.off-admin .off-admin-ok {
  background:#172a28 !important;
  border-color:#4b9173 !important;
  color:#edf9f1 !important;
}
html.theme-dark .app-site .off-admin .off-admin-alert,
html.theme-dark .app-site.off-admin .off-admin-alert {
  background:#301d28 !important;
  border-color:#b94b67 !important;
  color:#ffe8ee !important;
}
</style>
