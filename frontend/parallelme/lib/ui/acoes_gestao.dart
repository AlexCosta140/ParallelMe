part of 'administracao.dart';

const _sistema = 'api/admin/sistema';
const _comercial = 'api/admin/comercial';
const _suporte = 'api/admin/suporte';
const _politicas = 'api/admin/privacidade/politicas';
const _perfisGestao = 'SISTEMA.GERIR_PERFIS';
const _adminsGestao = 'SISTEMA.GERIR_ADMINISTRADORES';
const _manutencaoGestao = 'SISTEMA.GERIR_MANUTENCOES';
const _catalogoGestao = 'COMERCIAL.GERIR_CATALOGO';
const _filaGestao = 'SUPORTE.GERIR_FILA';
const _editorialGestao = 'SUPORTE.GERIR_CONTEUDO';
const _politicasGestao = 'PRIVACIDADE.GERIR_POLITICAS';
const _parametrosGestao = 'SISTEMA.GERIR_PARAMETROS';
const _codigo = r'^[A-Za-z0-9][A-Za-z0-9_.-]*$';
const _slug = r'^[a-z0-9]+(?:-[a-z0-9]+)*$';
const _nome120 = _CampoGestao('nome', 'Nome', max: 120);
const _descricao500 = _CampoGestao(
  'descricao',
  'Descrição',
  max: 500,
  opcional: true,
);
const _motivo = _CampoGestao(
  'motivo',
  'Motivo da alteração',
  max: 500,
  minTexto: 10,
);
const _ativo = _CampoGestao(
  'ativo',
  'Ativo',
  tipo: _TipoCampo.booleano,
  padrao: true,
);
const _ativa = _CampoGestao(
  'ativa',
  'Ativa',
  tipo: _TipoCampo.booleano,
  padrao: true,
);
const _venda = _CampoGestao(
  'disponivelParaVenda',
  'Disponível para venda',
  tipo: _TipoCampo.booleano,
  padrao: false,
);
const _mensalidade = _CampoGestao(
  'valorMensal',
  'Valor mensal em reais',
  tipo: _TipoCampo.decimal,
  minimo: 0,
);
const _ordem = _CampoGestao(
  'ordemExibicao',
  'Ordem de exibição',
  tipo: _TipoCampo.inteiro,
  minimo: 0,
  maximo: 32767,
  padrao: 0,
);
const _camposAviso = [
  _CampoGestao('conteudo.titulo', 'Título', max: 200),
  _CampoGestao('conteudo.mensagem', 'Mensagem', max: 2000),
  _CampoGestao('conteudo.inicioEm', 'Início', tipo: _TipoCampo.data),
  _CampoGestao('conteudo.fimEm', 'Fim', tipo: _TipoCampo.data),
  _motivo,
];
const _camposIncidente = [
  _CampoGestao('titulo', 'Título', max: 160),
  _CampoGestao(
    'impacto',
    'Impacto',
    opcoes: {'LEVE': 'Leve', 'PARCIAL': 'Parcial', 'GRAVE': 'Grave'},
  ),
];
const _camposComponente = [
  _nome120,
  _CampoGestao('descricao', 'Descrição', max: 300, opcional: true),
  _CampoGestao(
    'ordem',
    'Ordem',
    tipo: _TipoCampo.inteiro,
    minimo: 0,
    maximo: 10000,
    padrao: 0,
  ),
];
const _camposCredito = [
  _nome120,
  _descricao500,
  _ativo,
  _CampoGestao(
    'quantidadeCreditos',
    'Quantidade de créditos',
    tipo: _TipoCampo.inteiro,
    minimo: 1,
    maximo: 9007199254740991,
  ),
  _CampoGestao(
    'valor',
    'Valor em reais',
    tipo: _TipoCampo.decimal,
    minimo: 0.01,
  ),
];
const _camposEspaco = [_nome120, _descricao500, _mensalidade, _ativo, _venda];
const _camposLoja = [
  _CampoGestao('planoId', 'Identificador do plano', tipo: _TipoCampo.uuid),
  _CampoGestao(
    'aplicativo',
    'Identificador do aplicativo',
    max: 160,
    formato: _codigo,
  ),
  _CampoGestao(
    'produto',
    'Identificador do produto',
    max: 160,
    formato: _codigo,
  ),
];
const _camposEtiqueta = [
  _CampoGestao('nome', 'Nome', max: 80),
  _CampoGestao('descricao', 'Descrição', max: 300, opcional: true),
];
const _camposModelo = [
  _CampoGestao('titulo', 'Título', max: 100),
  _CampoGestao('texto', 'Resposta', max: 4000),
];
const _camposArtigo = [
  _CampoGestao(
    'tipoConteudo',
    'Tipo de conteúdo',
    opcoes: {'ARTIGO': 'Artigo', 'TUTORIAL': 'Tutorial', 'FAQ': 'FAQ'},
  ),
  _CampoGestao('titulo', 'Título', max: 200),
  _CampoGestao('resumo', 'Resumo', max: 500, opcional: true),
  _CampoGestao('conteudo', 'Conteúdo', max: 50000),
  _CampoGestao(
    'categoriaSuporteId',
    'Código da categoria',
    tipo: _TipoCampo.inteiro,
    minimo: 1,
    maximo: 32767,
    opcional: true,
  ),
  _ordem,
];
const _textoPolitica = [
  _CampoGestao('texto.titulo', 'Título', max: 200),
  _CampoGestao('texto.conteudo', 'Conteúdo', max: 100000),
  _CampoGestao('texto.urlPublica', 'URL pública', max: 2048, opcional: true),
  _CampoGestao('texto.obrigatoria', 'Obrigatória', tipo: _TipoCampo.booleano),
];

const _acoesGestao = [
  _AcaoGestao(
    'preco-vagas-admin',
    'Editar preço de vaga',
    'PUT',
    _precoVagasAdmin,
    'COMERCIAL.GERIR_PRECO_VAGAS_WEB',
    versao: 'versaoRegistro',
    campos: [
      _CampoGestao(
        'valorMensal',
        'Mensalidade por vaga',
        tipo: _TipoCampo.decimal,
        minimo: 0.01,
        maximo: 9999999.99,
      ),
      _CampoGestao('habilitado', 'Venda habilitada', tipo: _TipoCampo.booleano),
      _CampoGestao('motivo', 'Motivo da alteração', minTexto: 10, max: 500),
    ],
  ),
  _AcaoGestao(
    'configuracao-ia',
    'Editar modelo e limites da função',
    'PUT',
    'api/admin/ia/configuracoes/{plano}/{id}',
    'IA.GERIR_CONFIGURACOES',
    campoEstado: 'funcaoAtiva',
    estadoExigido: true,
    segmentosDoItem: {'{plano}': 'plano'},
    versao: 'versaoAtual',
    campos: [
      _CampoGestao('provedor', 'Código do provedor', max: 50),
      _CampoGestao('modelo', 'Código do modelo', max: 150),
      _CampoGestao(
        'creditosPorResposta', 'Créditos por resposta',
        tipo: _TipoCampo.inteiro, minimo: 1, maximo: 1000000,
      ),
      _CampoGestao(
        'maxTokensSaida', 'Limite de tokens de saída',
        tipo: _TipoCampo.inteiro, minimo: 256, maximo: 4096,
      ),
      _CampoGestao(
        'modeloComplexo', 'Modelo para casos complexos',
        max: 150, opcional: true, ajuda: 'Somente conversação do Plano C.',
      ),
      _CampoGestao(
        'limiarCaracteres', 'Limiar de caracteres',
        tipo: _TipoCampo.inteiro, minimo: 1, maximo: 16000, opcional: true,
        ajuda: 'Preencha junto ao modelo para casos complexos.',
      ),
      _CampoGestao('motivo', 'Motivo da alteração', max: 500, opcional: true),
    ],
  ),
  _AcaoGestao(
    'parametros',
    'Editar parâmetro do sistema',
    'PUT',
    '$_sistema/parametros/{id}',
    _parametrosGestao,
    efeitoRevisao:
        'O valor será atualizado para as rotinas que consultam este parâmetro.',
    camposRevisao: ['valor'],
    versao: 'versaoRegistro',
    campoEstado: 'editavel',
    estadoExigido: true,
    campos: [
      _CampoGestao(
        'valor',
        'Novo valor',
        tipo: _TipoCampo.inteiro,
        minimo: 0,
        maximo: 2147483647,
      ),
      _motivo,
    ],
  ),
  _AcaoGestao(
    'lista-perfis',
    'Criar perfil',
    'POST',
    '$_sistema/perfis',
    _perfisGestao,
    efeitoRevisao:
        'O perfil será criado no cadastro de perfis administrativos.',
    camposRevisao: ['codigo', 'nome', 'descricao'],
    campos: [
      _CampoGestao('codigo', 'Código', max: 60, formato: _codigo),
      _nome120,
      _descricao500,
    ],
  ),
  _AcaoGestao(
    'detalhe-perfis',
    'Editar perfil',
    'PUT',
    '$_sistema/perfis/{id}',
    _perfisGestao,
    efeitoRevisao: 'O nome e a descrição do perfil serão atualizados.',
    camposRevisao: ['nome', 'descricao'],
    campos: [_nome120, _descricao500],
  ),
  _AcaoGestao(
    'detalhe-perfis',
    'Ativar perfil',
    'PUT',
    '$_sistema/perfis/{id}/ativacao',
    _perfisGestao,
    efeitoRevisao:
        'O perfil voltará a ficar ativo para atribuição e uso no painel.',
    campoEstado: 'ativo',
    estadoExigido: false,
  ),
  _AcaoGestao(
    'detalhe-perfis',
    'Desativar perfil',
    'DELETE',
    '$_sistema/perfis/{id}/ativacao',
    _perfisGestao,
    efeitoRevisao:
        'O perfil deixará de estar ativo para atribuição e uso no painel.',
    campoEstado: 'ativo',
    estadoExigido: true,
  ),
  _AcaoGestao(
    'detalhe-perfis',
    'Conceder permissão ao perfil',
    'PUT',
    '$_sistema/perfis/{id}/permissoes/{alvo}',
    _perfisGestao,
    efeitoRevisao: 'A permissão selecionada será vinculada ao perfil.',
    camposRevisao: ['@alvo'],
    campos: [
      _CampoGestao(
        '@alvo',
        'Identificador da permissão',
        tipo: _TipoCampo.uuid,
      ),
    ],
  ),
  _AcaoGestao(
    'detalhe-perfis',
    'Remover permissão do perfil',
    'DELETE',
    '$_sistema/perfis/{id}/permissoes/{alvo}',
    _perfisGestao,
    efeitoRevisao:
        'O vínculo entre a permissão selecionada e este perfil será removido.',
    camposRevisao: ['@alvo'],
    campos: [
      _CampoGestao(
        '@alvo',
        'Identificador da permissão',
        tipo: _TipoCampo.uuid,
      ),
    ],
  ),
  _AcaoGestao(
    'lista-administradores',
    'Cadastrar administrador',
    'PUT',
    '$_sistema/administradores/usuarios/{alvo}',
    _adminsGestao,
    efeitoRevisao:
        'A conta indicada será cadastrada para acesso administrativo.',
    camposRevisao: ['@alvo'],
    campos: [
      _CampoGestao('@alvo', 'Identificador do usuário', tipo: _TipoCampo.uuid),
    ],
  ),
  _AcaoGestao(
    'detalhe-administradores',
    'Revogar acesso administrativo',
    'DELETE',
    '$_sistema/administradores/{id}/ativacao',
    _adminsGestao,
    efeitoRevisao:
        'O acesso administrativo do cadastro selecionado será revogado.',
    campoEstado: 'ativo',
    estadoExigido: true,
  ),
  _AcaoGestao(
    'detalhe-administradores',
    'Atribuir perfil ao administrador',
    'PUT',
    '$_sistema/administradores/{id}/perfis/{alvo}',
    _adminsGestao,
    efeitoRevisao: 'O perfil indicado será vinculado ao administrador.',
    camposRevisao: ['@alvo'],
    campos: [
      _CampoGestao('@alvo', 'Identificador do perfil', tipo: _TipoCampo.uuid),
    ],
  ),
  _AcaoGestao(
    'detalhe-administradores',
    'Remover perfil do administrador',
    'DELETE',
    '$_sistema/administradores/{id}/perfis/{alvo}',
    _adminsGestao,
    efeitoRevisao:
        'O vínculo com o perfil indicado será retirado do administrador.',
    camposRevisao: ['@alvo'],
    campos: [
      _CampoGestao('@alvo', 'Identificador do perfil', tipo: _TipoCampo.uuid),
    ],
  ),

  _AcaoGestao(
    'lista-manutencoes',
    'Criar aviso de manutenção',
    'POST',
    '$_sistema/manutencoes',
    _manutencaoGestao,
    efeitoRevisao: 'O aviso e seu período serão registrados.',
    camposRevisao: ['conteudo.titulo', 'conteudo.mensagem', 'conteudo.inicioEm', 'conteudo.fimEm'],
    campos: _camposAviso,
  ),
  _AcaoGestao(
    'aviso',
    'Editar aviso de manutenção',
    'PUT',
    '$_sistema/manutencoes/{id}',
    _manutencaoGestao,
    efeitoRevisao: 'O conteúdo e o período de manutenção serão atualizados.',
    camposRevisao: ['conteudo.titulo', 'conteudo.mensagem', 'conteudo.inicioEm', 'conteudo.fimEm'],
    campos: _camposAviso,
    versao: 'versaoRegistro',
  ),
  _AcaoGestao(
    'aviso',
    'Publicar ou cancelar aviso',
    'PATCH',
    '$_sistema/manutencoes/{id}/estado',
    _manutencaoGestao,
    efeitoRevisao: 'O aviso mudará de estado conforme a opção escolhida.',
    camposRevisao: ['estado'],
    campos: [
      _CampoGestao(
        'estado',
        'Novo estado do aviso',
        opcoes: {'PUBLICADO': 'Publicado', 'CANCELADO': 'Cancelado'},
      ),
      _motivo,
    ],
    versao: 'versaoRegistro',
  ),
  _AcaoGestao(
    'lista-incidentes',
    'Registrar incidente',
    'POST',
    '$_sistema/incidentes',
    _manutencaoGestao,
    efeitoRevisao:
        'O incidente será registrado com o título e o impacto informados.',
    camposRevisao: ['titulo', 'impacto'],
    campos: _camposIncidente,
    gerarId: 'incidenteId',
  ),
  _AcaoGestao(
    'incidente',
    'Editar incidente',
    'PUT',
    '$_sistema/incidentes/{id}',
    _manutencaoGestao,
    efeitoRevisao: 'O título e o impacto do incidente serão atualizados.',
    camposRevisao: ['titulo', 'impacto'],
    campos: _camposIncidente,
    versao: 'versaoRegistro',
  ),
  _AcaoGestao(
    'incidente',
    'Publicar atualização do incidente',
    'POST',
    '$_sistema/incidentes/{id}/atualizacoes',
    _manutencaoGestao,
    efeitoRevisao:
        'A atualização será vinculada ao incidente e poderá aparecer no status do serviço.',
    camposRevisao: ['estado', 'mensagem'],
    campos: [
      _CampoGestao(
        'estado',
        'Novo estado',
        opcoes: {
          'INVESTIGANDO': 'Em investigação',
          'IDENTIFICADO': 'Identificado',
          'MONITORANDO': 'Em monitoramento',
          'RESOLVIDO': 'Resolvido',
        },
      ),
      _CampoGestao('mensagem', 'Mensagem pública', max: 2000),
    ],
    versao: 'versaoRegistro',
  ),
  _AcaoGestao(
    'lista-componentes',
    'Criar componente do serviço',
    'POST',
    '$_sistema/componentes-status',
    _manutencaoGestao,
    efeitoRevisao:
        'O componente será registrado no catálogo do status do serviço.',
    camposRevisao: ['nome', 'descricao', 'ordem'],
    campos: [
      _CampoGestao('slug', 'Identificador público', max: 80, formato: _slug),
      ..._camposComponente,
    ],
  ),
  _AcaoGestao(
    'componente',
    'Editar componente do serviço',
    'PUT',
    '$_sistema/componentes-status/{id}',
    _manutencaoGestao,
    efeitoRevisao:
        'O cadastro do componente no catálogo de status será atualizado.',
    camposRevisao: ['nome', 'descricao', 'ordem'],
    campos: [..._camposComponente, _ativo],
    versao: 'versaoRegistro',
  ),
  _AcaoGestao(
    'incidente',
    'Vincular componente ao incidente',
    'PUT',
    '$_sistema/incidentes/{id}/componentes/{alvo}',
    _manutencaoGestao,
    efeitoRevisao: 'O componente indicado será associado ao incidente.',
    camposRevisao: ['@alvo'],
    campos: [
      _CampoGestao(
        '@alvo',
        'Identificador do componente',
        tipo: _TipoCampo.uuid,
      ),
    ],
  ),
  _AcaoGestao(
    'incidente',
    'Remover componente do incidente',
    'DELETE',
    '$_sistema/incidentes/{id}/componentes/{alvo}',
    _manutencaoGestao,
    efeitoRevisao:
        'A associação entre o incidente e o componente indicado será removida.',
    camposRevisao: ['@alvo'],
    campos: [
      _CampoGestao(
        '@alvo',
        'Identificador do componente',
        tipo: _TipoCampo.uuid,
      ),
    ],
  ),

  _AcaoGestao(
    'catalogo-plano',
    'Editar oferta do plano',
    'PUT',
    '$_comercial/planos/{id}',
    _catalogoGestao,
    campos: [
      _CampoGestao('nome', 'Nome', max: 100),
      _CampoGestao('descricao', 'Descrição', max: 1000, opcional: true),
      _CampoGestao(
        'valorMensal',
        'Mensalidade em reais',
        tipo: _TipoCampo.decimal,
        minimo: 0,
        opcional: true,
      ),
      _ordem,
    ],
    versao: 'versaoCatalogo',
  ),
  _AcaoGestao(
    'catalogo-plano',
    'Alterar disponibilidade do plano',
    'PUT',
    '$_comercial/planos/{id}/venda',
    _catalogoGestao,
    campos: [_venda],
    versao: 'versaoCatalogo',
  ),
  _AcaoGestao(
    'lista-catalogo-creditos',
    'Criar pacote de créditos',
    'POST',
    '$_comercial/creditos/pacotes',
    _catalogoGestao,
    campos: _camposCredito,
  ),
  _AcaoGestao(
    'catalogo-creditos',
    'Editar pacote de créditos',
    'PUT',
    '$_comercial/creditos/pacotes/{id}',
    _catalogoGestao,
    campos: _camposCredito,
    versao: 'versaoCatalogo',
  ),
  _AcaoGestao(
    'lista-catalogo-espaco',
    'Criar pacote de armazenamento',
    'POST',
    '$_comercial/armazenamento/pacotes',
    _catalogoGestao,
    campos: [
      _CampoGestao('codigo', 'Código', max: 40, formato: _codigo),
      _CampoGestao(
        'espacoBytes',
        'Espaço em bytes',
        tipo: _TipoCampo.inteiro,
        minimo: 1,
        maximo: 9007199254740991,
      ),
      ..._camposEspaco,
    ],
  ),
  _AcaoGestao(
    'catalogo-espaco',
    'Editar pacote de armazenamento',
    'PUT',
    '$_comercial/armazenamento/pacotes/{id}',
    _catalogoGestao,
    campos: _camposEspaco,
    versao: 'versaoCatalogo',
  ),
  _AcaoGestao(
    'lista-catalogo-GOOGLE_PLAY',
    'Cadastrar produto do Google Play',
    'POST',
    '$_comercial/lojas/GOOGLE_PLAY/produtos',
    _catalogoGestao,
    campos: [
      ..._camposLoja,
      _CampoGestao(
        'planoBase',
        'Plano base',
        max: 64,
        formato: r'^[a-z0-9][a-z0-9-]*$',
      ),
    ],
  ),
  _AcaoGestao(
    'lista-catalogo-APP_STORE',
    'Cadastrar produto da App Store',
    'POST',
    '$_comercial/lojas/APP_STORE/produtos',
    _catalogoGestao,
    campos: _camposLoja,
  ),
  _AcaoGestao(
    'catalogo-produto-loja',
    'Alterar publicação do produto da loja',
    'PUT',
    '$_comercial/lojas/produtos/{id}/publicacao',
    _catalogoGestao,
    campos: [_ativo],
    versao: 'versao',
  ),
  _AcaoGestao(
    'politica',
    'Editar tolerância de renovação',
    'PUT',
    '$_comercial/renovacoes/politica',
    'COMERCIAL.GERIR_TOLERANCIA',
    campos: [
      _CampoGestao(
        'toleranciaDias',
        'Dias de tolerância',
        tipo: _TipoCampo.inteiro,
        minimo: 0,
        maximo: 30,
      ),
      _motivo,
    ],
    versao: 'versaoRegistro',
  ),

  _AcaoGestao(
    'lista-etiquetas',
    'Criar etiqueta',
    'POST',
    '$_suporte/etiquetas',
    _filaGestao,
    campos: _camposEtiqueta,
  ),
  _AcaoGestao(
    'etiqueta',
    'Editar etiqueta',
    'PUT',
    '$_suporte/etiquetas/{id}',
    _filaGestao,
    campos: [..._camposEtiqueta, _ativa],
    versao: 'versaoRegistro',
  ),
  _AcaoGestao(
    'lista-modelos',
    'Criar modelo de resposta',
    'POST',
    '$_suporte/modelos-resposta',
    _filaGestao,
    campos: _camposModelo,
  ),
  _AcaoGestao(
    'modelo',
    'Editar modelo de resposta',
    'PUT',
    '$_suporte/modelos-resposta/{id}',
    _filaGestao,
    campos: [..._camposModelo, _ativo],
    versao: 'versaoRegistro',
  ),
  _AcaoGestao(
    'lista-artigos',
    'Criar artigo de ajuda',
    'POST',
    '$_suporte/artigos',
    _editorialGestao,
    campos: [
      _CampoGestao('slug', 'Identificador público', max: 180, formato: _slug),
      ..._camposArtigo,
    ],
  ),
  _AcaoGestao(
    'artigo',
    'Editar artigo de ajuda',
    'PUT',
    '$_suporte/artigos/{id}',
    _editorialGestao,
    campos: _camposArtigo,
    versao: 'versaoAtual',
  ),
  _AcaoGestao(
    'artigo',
    'Alterar publicação do artigo',
    'PUT',
    '$_suporte/artigos/{id}/publicacao',
    _editorialGestao,
    campos: [
      _CampoGestao(
        'statusPublicacao',
        'Situação',
        opcoes: {
          'RASCUNHO': 'Rascunho',
          'PUBLICADO': 'Publicado',
          'ARQUIVADO': 'Arquivado',
        },
      ),
    ],
    versao: 'versaoAtual',
  ),
  _AcaoGestao(
    'lista-politicas-lgpd',
    'Criar política de privacidade',
    'POST',
    _politicas,
    _politicasGestao,
    campos: [
      _CampoGestao(
        'tipoPolitica',
        'Tipo',
        opcoes: {
          'TERMOS_USO': 'Termos de uso',
          'PRIVACIDADE': 'Privacidade',
          'COOKIES': 'Cookies',
          'CONSENTIMENTO': 'Consentimento',
          'OUTRA': 'Outra',
        },
      ),
      _CampoGestao('codigo', 'Código', max: 80, formato: _codigo),
      _CampoGestao('versao', 'Versão', max: 40),
      ..._textoPolitica,
    ],
  ),
  _AcaoGestao(
    'politica-lgpd',
    'Editar política de privacidade',
    'PUT',
    '$_politicas/{id}',
    _politicasGestao,
    efeitoRevisao:
        'A versão selecionada receberá os dados editoriais informados.',
    camposRevisao: ['texto.titulo', 'texto.urlPublica', 'texto.obrigatoria'],
    campos: _textoPolitica,
    versao: 'versaoGestao',
  ),
  _AcaoGestao(
    'politica-lgpd',
    'Publicar política de privacidade',
    'PUT',
    '$_politicas/{id}/publicacao',
    _politicasGestao,
    efeitoRevisao: 'A versão selecionada será enviada para publicação.',
    versao: 'versaoGestao',
    campoEstado: 'ativa',
    estadoExigido: false,
  ),
  _AcaoGestao(
    'politica-lgpd',
    'Retirar política de privacidade',
    'POST',
    '$_politicas/{id}/retirada',
    _politicasGestao,
    efeitoRevisao: 'A versão selecionada será retirada de publicação.',
    versao: 'versaoGestao',
    campoEstado: 'ativa',
    estadoExigido: true,
  ),

  _AcaoGestao(
    'lista-confirmacao-email',
    'Editar confirmação de e-mail',
    'PUT',
    '$_sistema/configuracoes-operacionais/confirmacao-email',
    _parametrosGestao,
    grupoOperacional: true,
    campos: [_motivo],
    permissaoExtra: 'SEGURANCA.GERIR_PARAMETROS_OPERACIONAIS',
  ),
  _AcaoGestao(
    'lista-recuperacao-senha',
    'Editar recuperação de senha',
    'PUT',
    '$_sistema/configuracoes-operacionais/recuperacao-senha',
    _parametrosGestao,
    grupoOperacional: true,
    campos: [_motivo],
    permissaoExtra: 'SEGURANCA.GERIR_PARAMETROS_OPERACIONAIS',
  ),
  _AcaoGestao(
    'lista-convites-vida',
    'Editar regras de convites',
    'PUT',
    '$_sistema/configuracoes-operacionais/convites-vida',
    _parametrosGestao,
    grupoOperacional: true,
    campos: [_motivo],
  ),
  _AcaoGestao(
    'lista-regras-vida',
    'Editar regras das realidades',
    'PUT',
    '$_sistema/configuracoes-operacionais/regras-vida',
    _parametrosGestao,
    grupoOperacional: true,
    campos: [_motivo],
  ),
  _AcaoGestao(
    'lista-comprimento-senha',
    'Editar comprimento de senha',
    'PUT',
    '$_sistema/configuracoes-operacionais/comprimento-senha',
    _parametrosGestao,
    grupoOperacional: true,
    campos: [_motivo],
    permissaoExtra: 'SEGURANCA.GERIR_POLITICA_AUTENTICACAO',
  ),
  _AcaoGestao(
    'lista-historico-senha',
    'Editar política de histórico de senhas',
    'PUT',
    '$_sistema/configuracoes-operacionais/historico-senha',
    _parametrosGestao,
    grupoOperacional: true,
    campos: [_motivo],
    permissaoExtra: 'SEGURANCA.GERIR_POLITICA_AUTENTICACAO',
  ),
  _AcaoGestao(
    'lista-verificacao-senha',
    'Editar política de verificação de senha',
    'PUT',
    '$_sistema/configuracoes-operacionais/verificacao-senha',
    _parametrosGestao,
    grupoOperacional: true,
    campos: [_motivo],
    permissaoExtra: 'SEGURANCA.GERIR_POLITICA_AUTENTICACAO',
  ),
  _AcaoGestao(
    'lista-bloqueio-login',
    'Editar política de bloqueio de login',
    'PUT',
    '$_sistema/configuracoes-operacionais/bloqueio-login',
    _parametrosGestao,
    grupoOperacional: true,
    campos: [_motivo],
    permissaoExtra: 'SEGURANCA.GERIR_POLITICA_AUTENTICACAO',
  ),
  _AcaoGestao(
    'lista-duracao-sessao',
    'Editar duração da sessão',
    'PUT',
    '$_sistema/configuracoes-operacionais/duracao-sessao',
    _parametrosGestao,
    grupoOperacional: true,
    campos: [_motivo],
    permissaoExtra: 'SEGURANCA.GERIR_POLITICA_AUTENTICACAO',
  ),
];
