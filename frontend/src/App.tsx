import { Navigate, Route, Routes, useNavigate, useParams } from 'react-router'
import { AuthGate } from './components/AuthGate/AuthGate'
import { Layout } from './components/Layout/Layout'
import { PartCorrectionRecovery } from './components/PartCorrectionRecovery/PartCorrectionRecovery'
import type { CorrectionOwner } from './data/partCorrectionRecovery'
import type { UploadOwner } from './data/uploadRecovery'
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

function PartsRoute({
  canEdit,
  roles,
  uploadOwner,
  correctionOwner,
}: {
  canEdit: boolean
  roles: string[]
  uploadOwner: UploadOwner | null
  correctionOwner: CorrectionOwner | null
}) {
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
      roles={roles}
      uploadOwner={uploadOwner}
      correctionOwner={correctionOwner}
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
            {import.meta.env.VITE_PART_CORRECTION_RECOVERY === 'true' &&
              principal.userRoles.includes('admin') && (
                <PartCorrectionRecovery
                  owner={
                    principal.uploadOwner
                      ? {
                          ...principal.uploadOwner,
                          userDetails: principal.userDetails,
                        }
                      : null
                  }
                />
              )}
            <Routes>
              <Route path="/" element={<ProductsRoute canEdit={canEdit} />} />
              <Route
                path="/products/:productId/parts"
                element={
                  <PartsRoute
                    canEdit={canEdit}
                    roles={principal.userRoles}
                    uploadOwner={principal.uploadOwner}
                    correctionOwner={
                      principal.uploadOwner
                        ? {
                            ...principal.uploadOwner,
                            userDetails: principal.userDetails,
                          }
                        : null
                    }
                  />
                }
              />
              <Route path="*" element={<Navigate to="/" replace />} />
            </Routes>
          </Layout>
        )
      }}
    </AuthGate>
  )
}
