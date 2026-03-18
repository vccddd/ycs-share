import * as Y from 'yjs'
import { WebsocketProvider } from 'y-websocket'
import { yCollab, yUndoManagerKeymap } from 'y-codemirror.next'
import { EditorState } from '@codemirror/state'
import { EditorView, keymap } from '@codemirror/view'
import { minimalSetup } from 'codemirror'
import { indentUnit } from '@codemirror/language'
import { javascript } from '@codemirror/lang-javascript'
import { json } from '@codemirror/lang-json'
import { python } from '@codemirror/lang-python'
import { html } from '@codemirror/lang-html'
import * as random from 'lib0/random'

const docInput = document.querySelector('#doc-input')
const joinButton = document.querySelector('#join-button')
const newButton = document.querySelector('#new-button')
const languageSelect = document.querySelector('#language-select')
const tabSizeSelect = document.querySelector('#tabsize-select')
const docPill = document.querySelector('#doc-pill')
const metaPill = document.querySelector('#meta-pill')
const socketPill = document.querySelector('#socket-pill')
const peersPill = document.querySelector('#peers-pill')
const expiryPill = document.querySelector('#expiry-pill')
const editorRoot = document.querySelector('#editor')

let current = null

const userColors = [
  { color: '#30bced', light: '#30bced33' },
  { color: '#6eeb83', light: '#6eeb8333' },
  { color: '#ffbc42', light: '#ffbc4233' },
  { color: '#ecd444', light: '#ecd44433' },
  { color: '#ee6352', light: '#ee635233' },
  { color: '#9ac2c9', light: '#9ac2c933' },
  { color: '#8acb88', light: '#8acb8833' },
  { color: '#1be7ff', light: '#1be7ff33' }
]

const undoManager = ytext => new Y.UndoManager(ytext)

const languageExtension = language => {
  switch (language) {
    case 'javascript':
      return javascript()
    case 'typescript':
      return javascript({ typescript: true })
    case 'json':
      return json()
    case 'python':
      return python()
    case 'html':
      return html()
    default:
      return []
  }
}

const buildState = (ytext, awareness, language, tabSize) => EditorState.create({
  doc: ytext.toString(),
  extensions: [
    keymap.of([...yUndoManagerKeymap]),
    minimalSetup,
    EditorState.tabSize.of(tabSize),
    indentUnit.of(' '.repeat(tabSize)),
    EditorView.theme({
      '.cm-content': {
        tabSize: String(tabSize)
      }
    }),
    languageExtension(language),
    yCollab(ytext, awareness, { undoManager: undoManager(ytext) })
  ]
})

const randomDocName = () => `demo-${Math.random().toString(36).slice(2, 10)}`

const currentWsBase = () => {
  const protocol = window.location.protocol === 'https:' ? 'wss:' : 'ws:'
  return `${protocol}//${window.location.host}/ws`
}

const updatePresence = provider => {
  const activePeers = Array.from(provider.awareness.getStates().values())
    .filter(state => state && typeof state === 'object' && state.user && typeof state.user.name === 'string')

  peersPill.textContent = `peers: ${Math.max(activePeers.length, 1)}`
}

const formatExpiry = expiresAt => new Date(expiresAt).toLocaleString()

const ensureDocExists = async documentName => {
  const response = await fetch('/docs', {
    method: 'POST',
    headers: {
      'content-type': 'application/json'
    },
    body: JSON.stringify({
      documentName,
      language: languageSelect.value,
      tabSize: Number(tabSizeSelect.value)
    })
  })

  if (!response.ok) {
    throw new Error(`Failed to create or fetch document ${documentName}`)
  }

  return response.json()
}

const destroyCurrent = () => {
  if (!current) {
    return
  }

  current.provider.awareness.setLocalState(null)
  current.provider.destroy()
  current.view.destroy()
  current.ydoc.destroy()
  current = null
}

const connect = async documentName => {
  destroyCurrent()
  editorRoot.innerHTML = ''

  const docInfo = await ensureDocExists(documentName)

  const ydoc = new Y.Doc()
  const provider = new WebsocketProvider(currentWsBase(), docInfo.documentName, ydoc)
  const ytext = ydoc.getText('codemirror')
  const userColor = userColors[random.uint32() % userColors.length]

  provider.awareness.setLocalStateField('user', {
    name: `anon-${Math.floor(Math.random() * 1000)}`,
    color: userColor.color,
    colorLight: userColor.light
  })

  const view = new EditorView({
    state: buildState(ytext, provider.awareness, docInfo.language, docInfo.tabSize),
    parent: editorRoot
  })

  provider.on('status', event => {
    socketPill.textContent = `socket: ${event.status}`
  })

  provider.on('sync', isSynced => {
    socketPill.textContent = `socket: ${isSynced ? 'synced' : 'syncing'}`
  })

  provider.awareness.on('change', () => updatePresence(provider))
  updatePresence(provider)

  current = { provider, view, ydoc, ytext, documentName: docInfo.documentName, docInfo }
  docPill.textContent = `doc: ${docInfo.documentName}`
  metaPill.textContent = `meta: ${docInfo.language}, tab ${docInfo.tabSize}`
  expiryPill.textContent = `expires: ${formatExpiry(docInfo.expiresAt)}`
  docInput.value = docInfo.documentName
  languageSelect.value = docInfo.language
  tabSizeSelect.value = String(docInfo.tabSize)

  const url = new URL(window.location.href)
  url.searchParams.set('doc', docInfo.documentName)
  window.history.replaceState({}, '', url)
}

joinButton.addEventListener('click', async () => {
  const documentName = docInput.value.trim() || randomDocName()
  await connect(documentName)
})

newButton.addEventListener('click', async () => {
  await connect(randomDocName())
})

docInput.addEventListener('keydown', event => {
  if (event.key === 'Enter') {
    joinButton.click()
  }
})

const initialDoc = new URL(window.location.href).searchParams.get('doc') || randomDocName()
connect(initialDoc).catch(error => {
  console.error(error)
  socketPill.textContent = 'socket: error'
})
