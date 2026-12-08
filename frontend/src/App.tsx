import { Navigate, Route, Routes, useNavigate, useParams } from 'react-router'
import { AuthGate } from './components/AuthGate/AuthGate'
import { Layout } from './components/Layout/Layout'
import { PartsPage } from './pages/PartsPage'
import { ProductsPage } from './pages/ProductsPage'

function ProductsRoute({ canEdit }: { canEdit: boolean }) {
  const navigate = useNavigate()
  return (
    <ProductsPage
      canEdit={canEdit}
      onSelectProduct={(product) => navigate(`/products/${product.id}/parts`)}
    />
  )
}

function PartsRoute({ canEdit }: { canEdit: boolean }) {
  const navigate = useNavigate()
  const productId = Number(useParams().productId)
  if (!Number.isInteger(productId) || productId <= 0) {
    return <Navigate to="/" replace />
  }
  return (
    <PartsPage
      productId={productId}
      onBack={() => navigate('/')}
      canEdit={canEdit}
    />
  )
}

export default function App() {
  return (
    <AuthGate>
      {(principal) => {
        const canEdit = principal.userRoles.some(
          (role) => role === 'editor' || role === 'admin',
        )
        return (
          <Layout userDetails={principal.userDetails}>
            <Routes>
              <Route path="/" element={<ProductsRoute canEdit={canEdit} />} />
              <Route
                path="/products/:productId/parts"
                element={<PartsRoute canEdit={canEdit} />}
              />
              <Route path="*" element={<Navigate to="/" replace />} />
            </Routes>
          </Layout>
        )
      }}
    </AuthGate>
  )
}
