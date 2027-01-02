import AVKit
import Flutter
import PDFKit
import UIKit
import UserNotifications

@main
@objc class AppDelegate: FlutterAppDelegate, FlutterImplicitEngineDelegate {
  private var reproducao: FlutterMethodChannel?

  override func application(
    _ application: UIApplication,
    didFinishLaunchingWithOptions launchOptions: [UIApplication.LaunchOptionsKey: Any]?
  ) -> Bool {
    UNUserNotificationCenter.current().delegate = self
    return super.application(application, didFinishLaunchingWithOptions: launchOptions)
  }

  func didInitializeImplicitFlutterEngine(_ engineBridge: FlutterImplicitEngineBridge) {
    GeneratedPluginRegistrant.register(with: engineBridge.pluginRegistry)
    let canal = FlutterMethodChannel(
      name: "parallelme/reproducao",
      binaryMessenger: engineBridge.applicationRegistrar.messenger()
    )
    canal.setMethodCallHandler { [weak self] call, result in
      guard call.method == "abrir" else {
        result(FlutterMethodNotImplemented)
        return
      }
      guard let self else {
        result(FlutterError(code: "MIDIA_INDISPONIVEL", message: nil, details: nil))
        return
      }
      self.reproduzir(call, result: result)
    }
    reproducao = canal
  }

  private func reproduzir(_ call: FlutterMethodCall, result: @escaping FlutterResult) {
    let extensoes = ["audio/wav": "wav", "audio/mpeg": "mp3", "audio/mp4": "m4a", "video/mp4": "mp4", "application/pdf": "pdf"]
    guard let dados = call.arguments as? [String: Any],
      let formato = dados["formato"] as? String,
      let extensao = extensoes[formato],
      let bytes = (dados["bytes"] as? FlutterStandardTypedData)?.data,
      !bytes.isEmpty, bytes.count <= 10_485_760
    else {
      result(FlutterError(code: "MIDIA_INVALIDA", message: nil, details: nil))
      return
    }

    let nome = dados["nome"] as? String
    DispatchQueue.global(qos: .userInitiated).async {
      let arquivos = FileManager.default
      let diretorio = arquivos.temporaryDirectory.appendingPathComponent("previas-midias", isDirectory: true)
      let destino = diretorio.appendingPathComponent(UUID().uuidString).appendingPathExtension(extensao)
      do {
        try arquivos.createDirectory(at: diretorio, withIntermediateDirectories: true)
        if let anteriores = try? arquivos.contentsOfDirectory(
          at: diretorio,
          includingPropertiesForKeys: [.contentModificationDateKey]
        ) {
          for arquivo in anteriores {
            if let atributos = try? arquivo.resourceValues(forKeys: [.contentModificationDateKey]),
              let modificado = atributos.contentModificationDate,
              Date().timeIntervalSince(modificado) > 86_400
            {
              try? arquivos.removeItem(at: arquivo)
            }
          }
        }
        try bytes.write(to: destino, options: [.atomic, .completeFileProtection])
      } catch {
        DispatchQueue.main.async {
          result(FlutterError(code: "MIDIA_INDISPONIVEL", message: nil, details: nil))
        }
        return
      }

      DispatchQueue.main.async {
        let janela = UIApplication.shared.connectedScenes
          .compactMap { $0 as? UIWindowScene }
          .filter { $0.activationState == .foregroundActive }
          .flatMap { $0.windows }.first(where: { $0.isKeyWindow })
        guard let controlador = janela?.rootViewController,
          controlador.presentedViewController == nil
        else {
          try? FileManager.default.removeItem(at: destino)
          result(FlutterError(code: "MIDIA_INDISPONIVEL", message: nil, details: nil))
          return
        }
        let previa: UIViewController
        if formato == "application/pdf" {
          previa = DocumentoController(arquivo: destino, nome: nome)
        } else {
          previa = ReproducaoController(arquivo: destino, nome: nome)
        }
        let navegacao = UINavigationController(rootViewController: previa)
        navegacao.modalPresentationStyle = .fullScreen
        controlador.present(navegacao, animated: true)
        result(nil)
      }
    }
  }
}

private final class ReproducaoController: UIViewController {
  private let arquivo: URL
  private let player = AVPlayerViewController()

  init(arquivo: URL, nome: String?) {
    self.arquivo = arquivo
    super.init(nibName: nil, bundle: nil)
    title = nome
  }

  required init?(coder: NSCoder) { return nil }

  override func viewDidLoad() {
    super.viewDidLoad()
    view.backgroundColor = .black
    navigationItem.leftBarButtonItem = UIBarButtonItem(
      title: "Voltar", style: .plain, target: self, action: #selector(fechar)
    )
    player.player = AVPlayer(url: arquivo)
    player.allowsPictureInPicturePlayback = false
    addChild(player)
    player.view.translatesAutoresizingMaskIntoConstraints = false
    view.addSubview(player.view)
    NSLayoutConstraint.activate([
      player.view.topAnchor.constraint(equalTo: view.safeAreaLayoutGuide.topAnchor),
      player.view.bottomAnchor.constraint(equalTo: view.safeAreaLayoutGuide.bottomAnchor),
      player.view.leadingAnchor.constraint(equalTo: view.leadingAnchor),
      player.view.trailingAnchor.constraint(equalTo: view.trailingAnchor),
    ])
    player.didMove(toParent: self)
    player.player?.play()
  }

  @objc private func fechar() {
    player.player?.pause()
    dismiss(animated: true)
  }

  deinit {
    player.player?.replaceCurrentItem(with: nil)
    try? FileManager.default.removeItem(at: arquivo)
  }
}

private final class DocumentoController: UIViewController {
  private let arquivo: URL

  init(arquivo: URL, nome: String?) {
    self.arquivo = arquivo
    super.init(nibName: nil, bundle: nil)
    title = nome
  }

  required init?(coder: NSCoder) { return nil }

  override func viewDidLoad() {
    super.viewDidLoad()
    view.backgroundColor = .systemBackground
    navigationItem.leftBarButtonItem = UIBarButtonItem(
      title: "Voltar", style: .plain, target: self, action: #selector(fechar)
    )
    guard let documento = PDFDocument(url: arquivo), !documento.isLocked, documento.pageCount > 0 else {
      let aviso = UILabel()
      aviso.text = "Não foi possível abrir este PDF."
      aviso.textAlignment = .center
      aviso.numberOfLines = 0
      montar(aviso)
      return
    }

    let leitor = PDFView()
    leitor.document = documento
    leitor.autoScales = true
    leitor.displayMode = .singlePageContinuous
    montar(leitor)
  }

  private func montar(_ conteudo: UIView) {
    conteudo.translatesAutoresizingMaskIntoConstraints = false
    view.addSubview(conteudo)
    NSLayoutConstraint.activate([
      conteudo.topAnchor.constraint(equalTo: view.safeAreaLayoutGuide.topAnchor),
      conteudo.bottomAnchor.constraint(equalTo: view.safeAreaLayoutGuide.bottomAnchor),
      conteudo.leadingAnchor.constraint(equalTo: view.safeAreaLayoutGuide.leadingAnchor),
      conteudo.trailingAnchor.constraint(equalTo: view.safeAreaLayoutGuide.trailingAnchor),
    ])
  }

  @objc private func fechar() {
    dismiss(animated: true)
  }

  deinit {
    try? FileManager.default.removeItem(at: arquivo)
  }
}
