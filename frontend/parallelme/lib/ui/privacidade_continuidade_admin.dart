part of 'administracao.dart';

const _desidentificacoes = 'api/admin/privacidade/desidentificacoes';
const _prepararDesidentificacao = 'PRIVACIDADE.PREPARAR_DESIDENTIFICACAO';
const _revisarDesidentificacao = 'PRIVACIDADE.REVISAR_DESIDENTIFICACAO';
const _backupsContinuidade = 'api/admin/sistema/continuidade/backups';
const _registrarContinuidade = 'SISTEMA.REGISTRAR_CONTINUIDADE';
const _situacoesPedido = {
  'PENDENTE': 'Pendente',
  'APROVADO': 'Aprovado',
  'REJEITADO': 'Rejeitado',
  'CANCELADO': 'Cancelado',
  'APLICADO': 'Aplicado',
};
const _camposPedido = {
  'usuarioId': 'Conta',
  'situacao': 'Situação',
  'criadoEm': 'Solicitado em',
  'finalizadoEm': 'Finalizado em',
};
const _camposRevisaoRetencao = {
  'situacao': 'Situação',
  'revisaoVencida': 'Revisão vencida',
  'revisarEm': 'Revisar em',
  'referenciaEvidencia': 'Evidência',
  'criadoEm': 'Registrado em',
  'operadorId': 'Operador',
};

Dados _mostrarProntidaoConta(Dados dados) {
  final conta = objeto(dados['conta']);
  final pendencias = objeto(dados['pendencias']);
  return {
    ...conta,
    ...objeto(pendencias['financeiro']),
    ...pendencias,
    ...dados,
  };
}

Dados _mostrarPedidoDesidentificacao(Dados dados) => {
  ...dados,
  'situacao': _situacoesPedido[dados['status']] ?? dados['status'],
};

Dados _mostrarRetencao(Dados dados) {
  final escopo = dados['escopo'];
  final estado = dados['estado'];
  return {
    ...dados,
    if (dados['revisao'] case final Dados revisao) ...revisao,
    'versao': (dados['revisao'] as Dados?)?['revisaoId'] ?? 0,
    'escopoNome': switch (escopo) {
      'TEXTOS_LIVRES' => 'Textos livres',
      'BACKUPS' => 'Backups',
      'FORNECEDORES' => 'Fornecedores',
      _ => escopo,
    },
    'situacao': switch (estado) {
      'RETIDO' => 'Retido',
      'TRATADO' => 'Tratado',
      'PENDENTE' => 'Pendente',
      _ => estado,
    },
  };
}

const _consultasPrivacidade = {
  'contas-encerradas': _ConsultaOperacional(
    'Contas encerradas para revisão',
    '$_desidentificacoes/contas',
    _FormatoConsulta.paginada,
    {'dataAlteracao': 'Última alteração'},
    campoTitulo: 'usuarioId',
    identificador: 'usuarioId',
    destinos: ['prontidao-desidentificacao'],
  ),
  'prontidao-desidentificacao': _ConsultaOperacional(
    'Verificar pendências da conta',
    '$_desidentificacoes/contas/{id}/prontidao',
    _FormatoConsulta.detalhe,
    {
      'podePreparar': 'Pode preparar o pedido',
      'temAtividadePendente': 'Há atividade pendente',
      'administradorAtivo': 'Administrador ativo',
      'vidasPendentes': 'Realidades pendentes',
      'assinaturas': 'Assinaturas',
      'vidasAdicionais': 'Vagas adicionais',
      'pacotesEspaco': 'Pacotes de espaço',
      'pagamentos': 'Pagamentos',
      'estornos': 'Estornos',
    },
    campoTitulo: 'usuarioId',
    projetar: _mostrarProntidaoConta,
  ),
  'pedidos-desidentificacao': _ConsultaOperacional(
    'Pedidos de desidentificação',
    _desidentificacoes,
    _FormatoConsulta.paginada,
    _camposPedido,
    campoTitulo: 'pedidoId',
    identificador: 'pedidoId',
    destinos: ['pedido-desidentificacao'],
    filtro: 'status',
    opcoes: _situacoesPedido,
    projetar: _mostrarPedidoDesidentificacao,
  ),
  'pedido-desidentificacao': _ConsultaOperacional(
    'Detalhe do pedido',
    '$_desidentificacoes/{id}',
    _FormatoConsulta.detalhe,
    {
      ..._camposPedido,
      'solicitadoPor': 'Preparado por',
      'aprovadoPor': 'Aprovado por',
    },
    campoTitulo: 'pedidoId',
    destinos: ['historico-desidentificacao', 'retencao-conta'],
    projetar: _mostrarPedidoDesidentificacao,
  ),
  'historico-desidentificacao': _ConsultaOperacional(
    'Histórico de decisões',
    '$_desidentificacoes/{id}/historico',
    _FormatoConsulta.paginada,
    {'operadorId': 'Operador', 'motivo': 'Motivo', 'dataEvento': 'Data'},
    campoTitulo: 'acao',
  ),
  'retencao-conta': _ConsultaOperacional(
    'Situação da retenção',
    '$_desidentificacoes/{id}/retencao',
    _FormatoConsulta.lista,
    _camposRevisaoRetencao,
    campoTitulo: 'escopoNome',
    destinos: ['historico-retencao-conta'],
    projetar: _mostrarRetencao,
  ),
  'historico-retencao-conta': _ConsultaOperacional(
    'Histórico das revisões de retenção',
    '$_desidentificacoes/{id}/retencao/historico',
    _FormatoConsulta.paginada,
    _camposRevisaoRetencao,
    campoTitulo: 'escopoNome',
    projetar: _mostrarRetencao,
  ),
};

const _motivoPrivacidade = _CampoGestao(
  'motivo',
  'Motivo da decisão',
  max: 500,
);
const _evidenciaContinuidade = _CampoGestao(
  'evidenciaId',
  'Identificador da evidência',
  tipo: _TipoCampo.uuid,
);

const _acoesPrivacidadeContinuidade = [
  _AcaoGestao(
    'prontidao-desidentificacao',
    'Preparar pedido de desidentificação',
    'POST',
    '$_desidentificacoes/contas/{id}/pedidos',
    _prepararDesidentificacao,
    tituloFinalizacao: 'Pedido preparado para revisão',
    efeitoRevisao:
        'O pedido será registrado para revisão. A retirada dos identificadores ocorre em uma etapa posterior.',
    campoEstado: 'podePreparar',
    estadoExigido: true,
    campos: [_motivoPrivacidade],
  ),
  _AcaoGestao(
    'pedido-desidentificacao',
    'Aprovar pedido',
    'POST',
    '$_desidentificacoes/{id}/aprovacao',
    _revisarDesidentificacao,
    tituloFinalizacao: 'Pedido aprovado para aplicação',
    efeitoRevisao:
        'O pedido será aprovado para uma etapa separada de aplicação.',
    camposRevisao: ['retencaoRevisada'],
    campoEstado: 'status',
    estadoExigido: 'PENDENTE',
    campos: [
      _motivoPrivacidade,
      _CampoGestao(
        'retencaoRevisada',
        'Revisei as obrigações de retenção',
        tipo: _TipoCampo.booleano,
        exigeConfirmacao: true,
      ),
    ],
  ),
  _AcaoGestao(
    'pedido-desidentificacao',
    'Rejeitar pedido',
    'POST',
    '$_desidentificacoes/{id}/rejeicao',
    _revisarDesidentificacao,
    tituloFinalizacao: 'Pedido rejeitado',
    efeitoRevisao:
        'A decisão de rejeitar o pedido de desidentificação será registrada.',
    campoEstado: 'status',
    estadoExigido: 'PENDENTE',
    campos: [_motivoPrivacidade],
  ),
  _AcaoGestao(
    'pedido-desidentificacao',
    'Cancelar pedido',
    'POST',
    '$_desidentificacoes/{id}/cancelamento',
    _revisarDesidentificacao,
    tituloFinalizacao: 'Pedido cancelado',
    efeitoRevisao: 'O processo de desidentificação será cancelado.',
    permissaoAlternativa: _prepararDesidentificacao,
    campoEstado: 'status',
    estadoExigido: 'PENDENTE',
    outrosEstados: ['APROVADO'],
    campos: [_motivoPrivacidade],
  ),
  _AcaoGestao(
    'pedido-desidentificacao',
    'Aplicar remoção de identificadores',
    'POST',
    '$_desidentificacoes/{id}/aplicacao',
    _revisarDesidentificacao,
    tituloFinalizacao: 'Desidentificação aplicada',
    efeitoRevisao:
        'A aplicação do pedido aprovado removerá os identificadores previstos no processo. A remoção é definitiva.',
    camposRevisao: ['confirmoRemocao'],
    campoEstado: 'status',
    estadoExigido: 'APROVADO',
    aviso: 'A remoção é definitiva. Confira se está no pedido correto antes de reautenticar.',
    campos: [
      _motivoPrivacidade,
      _CampoGestao('senhaAtual', 'Sua senha atual', max: 1024, senha: true),
      _CampoGestao(
        'confirmoRemocao',
        'Confirmo a remoção definitiva dos identificadores',
        tipo: _TipoCampo.booleano,
        exigeConfirmacao: true,
      ),
    ],
  ),
  _AcaoGestao(
    'retencao-conta',
    'Registrar revisão de retenção',
    'PUT',
    '$_desidentificacoes/{id}/retencao/{escopo}',
    _revisarDesidentificacao,
    tituloFinalizacao: 'Revisão de retenção registrada',
    efeitoRevisao:
        'A revisão e a situação de retenção serão registradas no escopo selecionado.',
    camposRevisao: ['estado', 'revisarEm', 'referenciaEvidencia'],
    segmentosDoItem: {'{escopo}': 'escopo'},
    campoEstado: 'estadoPedido',
    estadoExigido: 'APROVADO',
    outrosEstados: ['APLICADO'],
    versao: 'versao',
    campos: [
      _CampoGestao(
        'estado',
        'Situação',
        opcoes: {'RETIDO': 'Retido', 'TRATADO': 'Tratado'},
      ),
      _CampoGestao(
        'revisarEm',
        'Data da próxima revisão',
        max: 10,
        formato: r'^\d{4}-\d{2}-\d{2}$',
        opcional: true,
        ajuda: 'AAAA-MM-DD. Preencha se escolher Retido.',
      ),
      _CampoGestao(
        'referenciaEvidencia',
        'Referência da evidência',
        max: 64,
        formato: r'^[A-Za-z0-9_-]{6,64}$',
      ),
    ],
  ),
  _AcaoGestao(
    'lista-backups',
    'Registrar backup',
    'POST',
    _backupsContinuidade,
    _registrarContinuidade,
    campos: [
      _CampoGestao(
        'escopo',
        'Escopo',
        opcoes: {'BANCO': 'Banco', 'ARQUIVOS': 'Arquivos'},
      ),
      _CampoGestao(
        'resultado',
        'Resultado',
        opcoes: {'CONCLUIDO': 'Concluído', 'FALHOU': 'Falhou'},
      ),
      _CampoGestao('inicioEm', 'Início', tipo: _TipoCampo.data),
      _CampoGestao('fimEm', 'Fim', tipo: _TipoCampo.data),
      _CampoGestao(
        'pontoRecuperacaoEm',
        'Ponto de recuperação',
        tipo: _TipoCampo.data,
        opcional: true,
      ),
      _evidenciaContinuidade,
    ],
  ),
  _AcaoGestao(
    'backup',
    'Iniciar ensaio de restauração',
    'POST',
    '$_backupsContinuidade/{id}/ensaios',
    _registrarContinuidade,
    tituloFinalizacao: 'Início do ensaio registrado',
    efeitoRevisao:
        'A operação registrará um ensaio de recuperação do backup selecionado.',
    camposRevisao: ['incidenteSimuladoEm', 'inicioEm'],
    campoEstado: 'resultado',
    estadoExigido: 'CONCLUIDO',
    gerarId: 'ensaioId',
    campos: [
      _CampoGestao(
        'incidenteSimuladoEm',
        'Incidente simulado em',
        tipo: _TipoCampo.data,
      ),
      _CampoGestao('inicioEm', 'Início do ensaio', tipo: _TipoCampo.data),
    ],
  ),
  _AcaoGestao(
    'ensaio',
    'Registrar resultado do ensaio',
    'PUT',
    '$_backupsContinuidade/{backupId}/ensaios/{id}/resultado',
    _registrarContinuidade,
    tituloFinalizacao: 'Resultado do ensaio registrado',
    efeitoRevisao: 'O resultado e a evidência do ensaio serão registrados.',
    camposRevisao: ['resultado', 'fimEm', 'evidenciaId'],
    segmentosDoItem: {'{backupId}': 'backupId'},
    campoEstado: 'resultado',
    estadoExigido: 'EM_CURSO',
    versao: 'versaoRegistro',
    campos: [
      _CampoGestao(
        'resultado',
        'Resultado',
        opcoes: {'VERIFICADO': 'Verificado', 'FALHOU': 'Falhou'},
      ),
      _CampoGestao('fimEm', 'Fim do ensaio', tipo: _TipoCampo.data),
      _evidenciaContinuidade,
    ],
  ),
];
