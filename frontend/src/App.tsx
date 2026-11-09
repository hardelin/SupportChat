import { useState } from 'react'
import './App.css'
import { OperatorConsole } from './components/OperatorConsole'
import { VisitorChat } from './components/VisitorChat'

type Mode = 'visitor' | 'operator'

function initialMode(): Mode {
  return window.location.hash === '#operator' ? 'operator' : 'visitor'
}

function App() {
  const [mode, setMode] = useState<Mode>(initialMode)

  function switchMode(next: Mode) {
    setMode(next)
    window.location.hash = next === 'operator' ? 'operator' : ''
  }

  return (
    <div className="app-shell">
      <nav className="mode-switch" aria-label="Режим интерфейса">
        <button
          type="button"
          className={mode === 'visitor' ? 'mode-button active' : 'mode-button'}
          onClick={() => switchMode('visitor')}
        >
          Посетитель
        </button>
        <button
          type="button"
          className={mode === 'operator' ? 'mode-button active' : 'mode-button'}
          onClick={() => switchMode('operator')}
        >
          Консоль оператора
        </button>
      </nav>

      {mode === 'visitor' ? <VisitorChat /> : <OperatorConsole />}
    </div>
  )
}

export default App
