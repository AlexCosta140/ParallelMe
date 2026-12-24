import 'dart:typed_data';
import 'dart:ui' as ui;

import 'package:file_selector/file_selector.dart';
import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';

class AvatarPerfil extends StatefulWidget {
  const AvatarPerfil({
    super.key,
    required this.api,
    required this.perfil,
    this.tamanho = 76,
  });

  final ParallelMeApi api;
  final Dados perfil;
  final double tamanho;

  @override
  State<AvatarPerfil> createState() => _AvatarPerfilState();
}

class _AvatarPerfilState extends State<AvatarPerfil> {
  late Future<Uint8List>? _foto = _carregar();

  Future<Uint8List>? _carregar() => widget.perfil['fotoPerfilUrl'] == null
      ? null
      : widget.api.obterFotoPerfil(widget.perfil['usuarioId'] as String);

  @override
  void didUpdateWidget(covariant AvatarPerfil oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (oldWidget.perfil != widget.perfil) _foto = _carregar();
  }

  @override
  Widget build(BuildContext context) => FutureBuilder(
    future: _foto,
    builder: (context, estado) => _FotoCircular(
      tamanho: widget.tamanho,
      bytes: estado.connectionState == ConnectionState.done
          ? estado.data
          : null,
    ),
  );
}

class _FotoCircular extends StatelessWidget {
  const _FotoCircular({
    required this.tamanho,
    this.bytes,
    this.preview = false,
  });

  final double tamanho;
  final Uint8List? bytes;
  final bool preview;

  Widget _vazia(BuildContext context) {
    final esquema = Theme.of(context).colorScheme;
    return ColoredBox(
      color: esquema.primary.withValues(alpha: .10),
      child: Icon(
        Icons.person_outline_rounded,
        size: tamanho * .48,
        color: esquema.primary,
      ),
    );
  }

  @override
  Widget build(BuildContext context) => ClipOval(
    child: SizedBox.square(
      dimension: tamanho,
      child: bytes == null
          ? _vazia(context)
          : Image.memory(
              bytes!,
              semanticLabel: preview
                  ? 'Prévia da foto de perfil'
                  : 'Foto de perfil',
              width: tamanho,
              height: tamanho,
              fit: BoxFit.cover,
              cacheWidth: (tamanho * MediaQuery.devicePixelRatioOf(context))
                  .round(),
              errorBuilder: (context, _, stack) => _vazia(context),
            ),
    ),
  );
}

class FotoPerfilTela extends StatefulWidget {
  const FotoPerfilTela({super.key, required this.api, required this.perfil});

  final ParallelMeApi api;
  final Dados perfil;

  @override
  State<FotoPerfilTela> createState() => _FotoPerfilTelaState();
}

class _FotoPerfilTelaState extends State<FotoPerfilTela> {
  Uint8List? _preview;
  bool _png = false;
  bool _ocupada = false;
  String? _erro;

  Future<void> _selecionar() async {
    if (_ocupada) return;
    setState(() {
      _ocupada = true;
      _erro = null;
    });
    try {
      final arquivo = await openFile(
        acceptedTypeGroups: const [
          XTypeGroup(
            label: 'PNG e JPEG',
            extensions: ['png', 'jpg', 'jpeg'],
            mimeTypes: ['image/png', 'image/jpeg'],
            uniformTypeIdentifiers: ['public.png', 'public.jpeg'],
          ),
        ],
      );
      if (arquivo == null || !mounted) return;
      final tamanho = await arquivo.length();
      if (tamanho <= 0 || tamanho > ParallelMeApi.limiteFotoPerfil) {
        throw const ApiFalha('Selecione uma imagem de até 2 MB.');
      }
      final bytes = await arquivo.readAsBytes();
      if (bytes.length < 8 || bytes.length > ParallelMeApi.limiteFotoPerfil) {
        throw const ApiFalha('Selecione uma imagem de até 2 MB.');
      }
      const assinaturaPng = [137, 80, 78, 71, 13, 10, 26, 10];
      final png = List.generate(
        assinaturaPng.length,
        (i) => bytes[i] == assinaturaPng[i],
      ).every((igual) => igual);
      if (!png && !(bytes[0] == 255 && bytes[1] == 216 && bytes[2] == 255)) {
        throw const ApiFalha('Selecione uma imagem PNG ou JPEG.');
      }
      final buffer = await ui.ImmutableBuffer.fromUint8List(bytes);
      try {
        final imagem = await ui.ImageDescriptor.encoded(buffer);
        try {
          if (imagem.width > 4096 || imagem.height > 4096) {
            throw const ApiFalha('A imagem pode ter até 4096 pixels por lado.');
          }
        } finally {
          imagem.dispose();
        }
      } finally {
        buffer.dispose();
      }
      if (mounted)
        setState(() {
          _preview = bytes;
          _png = png;
        });
    } catch (erro) {
      if (mounted)
        setState(
          () => _erro = erro is ApiFalha
              ? erro.mensagem
              : 'Não foi possível abrir a imagem. Confira o arquivo e tente novamente.',
        );
    } finally {
      if (mounted) setState(() => _ocupada = false);
    }
  }

  Future<void> _executar(Future<void> Function() acao) async {
    if (_ocupada) return;
    setState(() {
      _ocupada = true;
      _erro = null;
    });
    try {
      await acao();
      if (mounted) Navigator.of(context).pop(true);
    } catch (erro) {
      if (mounted)
        setState(() {
          _ocupada = false;
          _erro = erroVisivel(erro);
        });
    }
  }

  Future<void> _remover() async {
    if (!await revisarAcao(
          context,
          titulo: 'Remover foto de perfil',
          item: 'Foto atual do perfil',
          efeito: 'Sua conta passará a exibir o ícone padrão.',
          confirmar: 'Remover',
          icone: Icons.account_circle_outlined,
        ) ||
        !mounted)
      return;
    await _executar(() async {
      await widget.api.excluir('api/usuarios/me/foto');
    });
  }

  @override
  Widget build(BuildContext context) {
    final preview = _preview;
    return Scaffold(
      appBar: AppBar(title: const Text('Foto de perfil')),
      body: ColunaCentral(
        largura: 620,
        children: [
          PainelCosmos(
            child: Column(
              children: [
                if (preview == null)
                  AvatarPerfil(
                    api: widget.api,
                    perfil: widget.perfil,
                    tamanho: 148,
                  )
                else
                  _FotoCircular(tamanho: 148, bytes: preview, preview: true),
                const SizedBox(height: 16),
                const Text(
                  'PNG ou JPEG de até 2 MB e 4096 pixels por lado.',
                  textAlign: TextAlign.center,
                ),
                const SizedBox(height: 12),
                OutlinedButton.icon(
                  onPressed: _ocupada ? null : _selecionar,
                  icon: const Icon(Icons.photo_library_outlined),
                  label: const Text('Escolher imagem'),
                ),
              ],
            ),
          ),
          const SizedBox(height: 16),
          if (_erro != null) ...[
            Aviso(_erro!, erro: true),
            const SizedBox(height: 12),
          ],
          if (preview != null)
            AcaoPrincipal(
              'Salvar foto',
              ocupado: _ocupada,
              acao: () async {
                final png = _png;
                final confirmou = await revisarAcao(
                  context,
                  titulo: 'Revisar nova foto de perfil',
                  item: 'Prévia da foto',
                  efeito: 'A imagem selecionada substituirá a foto atual.',
                  confirmar: 'Salvar foto',
                  icone: Icons.account_circle_outlined,
                  complemento: Center(
                    child: _FotoCircular(
                      tamanho: 148,
                      bytes: preview,
                      preview: true,
                    ),
                  ),
                );
                if (!confirmou || !mounted || _ocupada) return;
                await _executar(
                  () => widget.api.salvarFotoPerfil(preview, png: png),
                );
              },
            ),
          if (preview != null)
            TextButton(
              onPressed: _ocupada
                  ? null
                  : () => setState(() => _preview = null),
              child: const Text('Descartar seleção'),
            )
          else if (widget.perfil['fotoPerfilUrl'] != null)
            OutlinedButton(
              onPressed: _ocupada ? null : _remover,
              child: const Text('Remover foto atual'),
            ),
        ],
      ),
    );
  }
}
