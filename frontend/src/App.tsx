import { FoundationLayout } from './layouts/FoundationLayout';
import { FoundationStatusPage } from './pages/FoundationStatusPage';

export function App() {
  return (
    <FoundationLayout>
      <FoundationStatusPage />
    </FoundationLayout>
  );
}

export default App;
