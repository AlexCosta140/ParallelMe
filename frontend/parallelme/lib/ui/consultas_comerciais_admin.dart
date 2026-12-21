part of 'administracao.dart';

const _comprasEspacoAdmin = 'api/admin/comercial/compras-espaco';
const _comprasVagasAdmin = 'api/admin/comercial/vidas-adicionais/compras';
const _mudancasPlanoAdmin = 'api/admin/comercial/mudancas-plano';
const _precoVagasAdmin =
    'api/admin/comercial/vidas-adicionais/planos/{id}/preco';
const _consultarVagasWeb = 'COMERCIAL.CONSULTAR_VAGAS_WEB';

const _gruposComerciais = {
  ('Compras de armazenamento', 'COMERCIAL.CONSULTAR_COMPRAS_ESPACO'): [
    'compras-espaco-admin',
    'compras-espaco-sem-cota',
    'compras-espaco-resumo',
  ],
  ('Compras de vagas', _consultarVagasWeb): [
    'compras-vagas-admin',
    'compras-vagas-sem-liberacao',
  ],
  ('Reduções de plano', 'COMERCIAL.CONSULTAR_MUDANCAS_PLANO'): [
    'mudancas-plano-fila',
    'mudancas-plano-resumo',
  ],
  ('Pagamentos de upgrade', 'FINANCEIRO.ESTORNAR'): ['upgrades-sem-aplicacao'],
};

const _camposCompraAdicional = {
  'estado': 'Situação da compra',
  'estadoPagamento': 'Situação do pagamento',
  'valor': 'Valor',
  'moeda': 'Moeda',
  'criadaEm': 'Registrada em',
  'validaAte': 'Válida até',
};
const _camposCompraEspaco = {
  ..._camposCompraAdicional,
  'espacoBytes': 'Espaço em bytes',
  'confirmadaEm': 'Confirmada em',
};
const _camposMudancaPlano = {
  'status': 'Situação',
  'solicitadoEm': 'Solicitado em',
  'aplicarEm': 'Previsto para',
  'aplicadoEm': 'Aplicado em',
  'canceladoEm': 'Cancelado em',
  'checkoutEmitido': 'Checkout emitido',
};
const _estadosCompras = {
  'PENDENTE': 'Pendente',
  'ATIVA': 'Ativa',
  'EXPIRADA': 'Expirada',
  'ESTORNADA': 'Estornada',
};

const _consultasComerciaisAdmin = {
  'compras-espaco-admin': _ConsultaOperacional(
    'Histórico de compras de espaço',
    _comprasEspacoAdmin,
    _FormatoConsulta.paginada,
    _camposCompraEspaco,
    campoTitulo: 'nome',
    identificador: 'transacaoId',
    destinos: ['compras-espaco-detalhe'],
    filtro: 'estado',
    opcoes: {..._estadosCompras, 'SEM_COTA': 'Sem aplicação da cota'},
  ),
  'compras-espaco-sem-cota': _ConsultaOperacional(
    'Compras de espaço sem aplicação da cota',
    '$_comprasEspacoAdmin/conciliacao',
    _FormatoConsulta.paginada,
    _camposCompraEspaco,
    campoTitulo: 'nome',
    identificador: 'transacaoId',
    destinos: ['compras-espaco-detalhe'],
  ),
  'compras-espaco-detalhe': _ConsultaOperacional(
    'Detalhe da compra de espaço',
    '$_comprasEspacoAdmin/{id}',
    _FormatoConsulta.detalhe,
    {
      ..._camposCompraEspaco,
      'transacaoId': 'Transação',
      'usuarioId': 'Titular',
      'pacoteId': 'Código do pacote',
    },
    campoTitulo: 'nome',
  ),
  'compras-espaco-resumo': _ConsultaOperacional(
    'Resumo das compras de espaço',
    '$_comprasEspacoAdmin/resumo',
    _FormatoConsulta.detalhe,
    {
      'pendentes': 'Pendentes',
      'vigentes': 'Vigentes',
      'aConciliar': 'A conciliar',
      'estornadas': 'Estornadas',
    },
  ),
  'compras-vagas-admin': _ConsultaOperacional(
    'Histórico de compras de vagas',
    _comprasVagasAdmin,
    _FormatoConsulta.paginada,
    {..._camposCompraAdicional, 'vagas': 'Vagas'},
    campoTitulo: 'transacaoId',
    filtro: 'estado',
    opcoes: {..._estadosCompras, 'SEM_VAGAS': 'Sem liberação das vagas'},
  ),
  'compras-vagas-sem-liberacao': _ConsultaOperacional(
    'Compras sem liberação das vagas',
    '$_comprasVagasAdmin/conciliacao',
    _FormatoConsulta.paginada,
    {..._camposCompraAdicional, 'vagas': 'Vagas'},
    campoTitulo: 'transacaoId',
  ),
  'mudancas-plano-fila': _ConsultaOperacional(
    'Fila de reduções de plano',
    '$_mudancasPlanoAdmin/fila',
    _FormatoConsulta.paginada,
    _camposMudancaPlano,
    identificador: 'id',
    destinos: ['mudancas-plano-detalhe'],
  ),
  'mudancas-plano-detalhe': _ConsultaOperacional(
    'Detalhe da redução de plano',
    '$_mudancasPlanoAdmin/{id}',
    _FormatoConsulta.detalhe,
    {
      ..._camposMudancaPlano,
      'assinaturaId': 'Assinatura',
      'planoAtualId': 'Plano original',
      'planoDestinoId': 'Plano de destino',
    },
  ),
  'mudancas-plano-resumo': _ConsultaOperacional(
    'Resumo de reduções de plano',
    '$_mudancasPlanoAdmin/resumo',
    _FormatoConsulta.detalhe,
    {
      'agendados': 'Agendadas',
      'disponiveisParaCheckout': 'Disponíveis para checkout',
      'comCheckoutEmitido': 'Com checkout emitido',
      'aplicados': 'Aplicadas',
    },
  ),
  'upgrades-sem-aplicacao': _ConsultaOperacional(
    'Upgrades pagos sem aplicação',
    'api/admin/financeiro/upgrades/sem-aplicacao',
    _FormatoConsulta.paginada,
    {
      'estado': 'Situação do upgrade',
      'statusPagamento': 'Situação do pagamento',
      'valor': 'Valor',
      'moeda': 'Moeda',
      'assinaturaId': 'Assinatura',
      'planoDestinoId': 'Plano de destino',
      'confirmadoEm': 'Pagamento confirmado em',
    },
    campoTitulo: 'transacaoId',
  ),
  'preco-vagas-admin': _ConsultaOperacional(
    'Preço das vagas adicionais',
    _precoVagasAdmin,
    _FormatoConsulta.detalhe,
    {'valorMensal': 'Valor mensal por vaga', 'habilitado': 'Venda habilitada'},
    permissaoExtra: _consultarVagasWeb,
    campoTitulo: 'situacao',
    dadosAusentes: {'situacao': 'Preço ainda não configurado'},
  ),
};
