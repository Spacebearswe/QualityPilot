import { Navigate, Route, Routes, useNavigate, useParams } from 'react-router'
import { Layout } from './components/Layout/Layout'
import { PartsPage } from './pages/PartsPage'
import { ProductsPage } from './pages/ProductsPage'

function ProductsRoute() {
  const navigate = useNavigate()
  return (
    <ProductsPage
      onSelectProduct={(product) => navigate(`/products/${product.id}/parts`)}
    />
  )
}

function PartsRoute() {
  const navigate = useNavigate()
  const productId = Number(useParams().productId)
  if (!Number.isInteger(productId) || productId <= 0) {
    return <Navigate to="/" replace />
  }
  return <PartsPage productId={productId} onBack={() => navigate('/')} />
}

export default function App() {
  return (
    <Layout>
      <Routes>
        <Route path="/" element={<ProductsRoute />} />
        <Route path="/products/:productId/parts" element={<PartsRoute />} />
        <Route path="*" element={<Navigate to="/" replace />} />
      </Routes>
    </Layout>
  )
}
