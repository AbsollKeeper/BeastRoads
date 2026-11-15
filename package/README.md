# Beast Roads

**[English](#english) · [Português](#português)**

---

## English

Hitch your tamed lox, bear or asksvin to a cart and ride it. Build road signs, link them with stone roads, and send the animal with its loaded cart to another sign on its own while you keep working.

Needs [Beastkeeper](https://thunderstore.io/c/valheim/p/DJAventuras/Beastkeeper/): the lasso, taming and riding come from it.

### Pulling a cart

- **Hitch:** lead a tamed **lox**, **bear** or **asksvin** on your lasso to a cart and press **E** on the cart. The animal steps in front of the handle and two ropes tie the cart to its rear.
- **Pull:** press **E** on the animal to ride it. While it pulls it only walks, at a steady pace: bear 3.2 m/s, lox 4 m/s, asksvin 5 m/s. The cart weighs no more than an empty one, whatever is in it, and it isn't hurt by bumps on the way (only by a real crash). Left alone, the animal stands still.
- **Load (in cart slots, not weight):** a **lox** pulls a full cart (all **18** slots), an **asksvin** **13** of the 18 slots, a **bear** **9**. While it is hitched only the cart's first slots (row by row from the top left) take new stacks; the others show dark with a red X (items still stack onto what is there, and anything in a blocked slot can still be taken out), and a cart that is already fuller can't be hitched to it. Behind an animal what is in the cart weighs nothing: loaded, it pulls as easily as empty (pulled on foot it is as heavy as in the game).
- **Unhitch:** hold **E** on the cart's handle. If you hold your lasso, the animal goes back on your rope.
- The hitch survives saving and reloading. Holding E on the handle of a hitched cart unhitches it instead of taking it (a quick press does nothing); its box still opens.

### Road signs

Build the **Road Sign** with the hammer (Misc tab, near a workbench: 6 wood, 1 coal). Pressing **E** on it opens its window.

- **Name it** with *Rename*. The name shows on the sign and on your map.
- **The circle in front:** animals arrive in a circle in front of the sign, and to register or send an animal it must stand inside it. The circle must be clear (no buildings, rocks or trees) and have a stone road in it. A dashed circle shows it while you place the sign, while its window is open and when you ride up to it recording a road: **green** when it is fine, **red** when not.
- **Your map:** the signs you have been near show on your map. Signs you have never come near stay hidden.
- **It doesn't break:** enemies, animals, drake fire and weather can't damage a road sign (a broken sign would take its roads with it). Take it down with the hammer: its roads are forgotten, and a new sign in its place needs its roads recorded again.

### Roads

1. At a sign, press **Register new road**.
2. Ride an animal that pulls a cart along a **stone road** (ground paved with the hoe, or stone and marble floors) to another road sign.
3. Leave the road and a countdown starts: get back on it within **30 seconds** or the recording stops.
4. Ride into the circle in front of the other sign and the two are linked, with the length you rode (every bend counts; it is never shorter than the straight line between the signs). A road works both ways, and if you record a shorter one between the same two signs, the shorter length is kept.

### Sending an animal

1. Bring the animal into the sign's circle and press **Register** in the window.
2. Load its cart, hitch it, get off (the animal stays in the circle).
3. Press **Send** and pick the destination by its name from the list (this sign is left out). Only signs a road leads to can be picked: remembering which name is where is up to you. Roads join up: with a road from A to B and another from B to C, you can send from C straight to A (the list shows "via B"). The shortest way is taken.
4. The animal and its cart leave. They travel as fast as the animal pulls the cart when you ride it: the time is the way's length divided by that speed (bear 3.2 m/s, lox 4 m/s, **asksvin 5 m/s**, the fastest), at least 20 seconds. 900 m take an asksvin 3 minutes, a lox 3:45 and a bear 4:42.
5. They don't appear on their own: you carry the delivery with you (far signs aren't loaded, so nothing else could). Go to the destination sign and press **Receive delivery** once the time is up and the area is clear. Only the player who sent it can receive it. The window of any road sign (the one you sent from too) lists your deliveries on the way to other signs, with the time left until each arrives. The animal arrives hitched to its loaded cart. Unloading is up to you.

The animal is now registered at the sign it went to. It never comes back on its own.

### Requirements

- [BepInExPack Valheim](https://thunderstore.io/c/valheim/p/denikson/BepInExPack_Valheim/)
- [Beastkeeper](https://thunderstore.io/c/valheim/p/DJAventuras/Beastkeeper/)
- Every player needs it (the signs are objects of this mod). The server doesn't need it.

### Installation

**r2modman / Thunderstore Mod Manager:** click *Install* (Beastkeeper comes with it). To install a downloaded zip: Settings → *Import local mod*.

**Nexus Mods / Vortex:** also on [Nexus Mods](https://www.nexusmods.com/valheim/mods/4969).

**Manual:**
1. Install Beastkeeper.
2. Extract the zip.
3. Copy the `plugins/BeastRoads` folder into `Valheim/BepInEx/plugins/`.
   Result: `Valheim/BepInEx/plugins/BeastRoads/BeastRoads.dll`.
4. Launch the game.

To update, delete the old `BeastRoads` folder before copying the new one.

### Configuration

Press **F1** in game (requires Configuration Manager) or edit `BepInEx/config/felih.BeastRoads.cfg`. The loads (in cart slots) and speeds of the animals are fixed and can't be changed.

| Option | Default | What it does |
|---|---|---|
| Enabled | on | Animals pull carts and road signs work. |
| DetailedLog | off | Writes details to the BepInEx log (for bug reports). |

---

## Português

Atrele seu lox, urso ou asksvin domado a uma carroça e monte nele. Construa placas de estrada, ligue-as com estradas de pedra e mande o animal com a carroça carregada sozinho para outra placa enquanto você continua trabalhando.

Precisa do [Beastkeeper](https://thunderstore.io/c/valheim/p/DJAventuras/Beastkeeper/): o laço, a doma e a montaria vêm dele.

### Puxando a carroça

- **Atrelar:** leve um **lox**, **urso** ou **asksvin** domado no laço até uma carroça e aperte **E** na carroça. O animal se posiciona na frente do puxador e duas cordas prendem a carroça na traseira dele.
- **Puxar:** aperte **E** no animal para montar nele. Enquanto puxa, ele só anda, num passo constante: urso 3,2 m/s, lox 4 m/s, asksvin 5 m/s. A carroça não pesa mais que uma vazia, seja o que for que estiver nela, e não se machuca com os solavancos do caminho (só numa batida de verdade). Sozinho, o animal fica parado.
- **Carga (em espaços da carroça, não em peso):** um **lox** puxa a carroça cheia (os **18** espaços), um **asksvin** **13** dos 18 espaços e um **urso** **9**. Enquanto ele está atrelado, só os primeiros espaços da carroça (fileira por fileira, a partir do canto superior esquerdo) aceitam pilhas novas; os outros aparecem escuros com um X vermelho (os itens continuam empilhando no que já está lá, e o que estiver num espaço bloqueado ainda pode ser retirado), e uma carroça mais cheia não pode ser atrelada a ele. Atrás de um animal, o que está na carroça não pesa nada: carregada, ela é tão leve de puxar quanto vazia (puxada a pé, pesa como no jogo normal).
- **Soltar:** segure **E** no puxador da carroça. Se você estiver segurando o laço, o animal volta para ele.
- O atrelamento continua depois de salvar e recarregar. Segurar E no puxador de uma carroça atrelada solta o animal em vez de pegar a carroça (um toque rápido não faz nada); o baú dela continua abrindo.

### Placas de estrada

Construa a **Road Sign** com o martelo (aba Misc, perto de uma bancada: 6 de madeira, 1 de carvão). **E** nela abre a janela da placa.

- **Dê um nome** com *Rename*. O nome aparece na placa e no seu mapa.
- **O círculo na frente:** os animais chegam num círculo na frente da placa, e para registrar ou enviar um animal ele precisa estar dentro dele. O círculo precisa estar livre (sem construções, pedras ou árvores) e ter estrada de pedra dentro. Um círculo tracejado mostra essa área enquanto você posiciona a placa, enquanto a janela dela está aberta e quando você chega nela gravando uma estrada: **verde** quando está tudo certo, **vermelho** quando não.
- **Seu mapa:** as placas de que você já chegou perto aparecem no seu mapa. As que você nunca visitou ficam escondidas.
- **Ela não quebra:** inimigos, animais, fogo de drake e o tempo não danificam a placa de estrada (uma placa quebrada levaria as estradas junto). Desmonte com o martelo: as estradas dela são esquecidas, e uma placa nova no lugar precisa ter as estradas gravadas de novo.

### Estradas

1. Numa placa, aperte **Register new road**.
2. Monte num animal atrelado a uma carroça e siga por uma **estrada de pedra** (chão pavimentado com a enxada, ou pisos de pedra e mármore) até outra placa.
3. Saiu da estrada, começa uma contagem: volte para ela em até **30 segundos** ou a gravação para.
4. Entrou no círculo na frente da outra placa, as duas ficam ligadas, com o comprimento que você percorreu (cada curva conta; nunca fica menor que a linha reta entre as placas). A estrada vale nos dois sentidos, e se você gravar uma mais curta entre as mesmas duas placas, fica o comprimento menor.

### Enviando um animal

1. Leve o animal para dentro do círculo da placa e aperte **Register** na janela.
2. Carregue a carroça, atrele o animal e desça dele (o animal fica no círculo).
3. Aperte **Send** e escolha o destino pelo nome na lista (a placa de onde sai fica de fora). Só dá pra escolher placas ligadas por estrada: lembrar qual nome fica onde é com você. As estradas se juntam: com uma estrada de A até B e outra de B até C, dá pra enviar de C direto para A (a lista mostra "via B"). Vai sempre pelo caminho mais curto.
4. O animal e a carroça partem. Eles viajam na mesma velocidade em que o animal puxa a carroça com você montado: o tempo é o comprimento do caminho dividido por essa velocidade (urso 3,2 m/s, lox 4 m/s, **asksvin 5 m/s**, o mais rápido), no mínimo 20 segundos. 900 m levam 3 minutos de asksvin, 3:45 de lox e 4:42 de urso.
5. Eles não aparecem sozinhos: a entrega fica com você (placas distantes não ficam carregadas, então nada mais poderia guardá-la). Vá até a placa de destino e aperte **Receive delivery** quando o tempo acabar e a área estiver livre. Só o jogador que enviou pode receber. A janela de qualquer placa de estrada (inclusive a de onde saiu) lista as suas entregas a caminho de outras placas, com o tempo que falta para cada uma chegar. O animal chega atrelado à carroça carregada. Descarregar fica com você.

Agora o animal fica registrado na placa para onde foi. Ele nunca volta sozinho.

### Requisitos

- [BepInExPack Valheim](https://thunderstore.io/c/valheim/p/denikson/BepInExPack_Valheim/)
- [Beastkeeper](https://thunderstore.io/c/valheim/p/DJAventuras/Beastkeeper/)
- Todos os jogadores precisam do mod (as placas são objetos dele). O servidor não precisa.

### Instalação

**r2modman / Thunderstore Mod Manager:** clique em *Install* (o Beastkeeper vem junto). Para instalar um zip baixado: Settings → *Import local mod*.

**Nexus Mods / Vortex:** também está no [Nexus Mods](https://www.nexusmods.com/valheim/mods/4969).

**Manual:**
1. Instale o Beastkeeper.
2. Extraia o zip.
3. Copie a pasta `plugins/BeastRoads` para `Valheim/BepInEx/plugins/`.
   Resultado: `Valheim/BepInEx/plugins/BeastRoads/BeastRoads.dll`.
4. Abra o jogo.

Para atualizar, apague a pasta `BeastRoads` antiga antes de copiar a nova.

### Configuração

Aperte **F1** no jogo (precisa do Configuration Manager) ou edite `BepInEx/config/felih.BeastRoads.cfg`. As cargas (em espaços da carroça) e as velocidades dos animais são fixas e não podem ser mudadas.

| Opção | Padrão | O que faz |
|---|---|---|
| Enabled | ligado | Os animais puxam carroças e as placas funcionam. |
| DetailedLog | desligado | Escreve detalhes no log do BepInEx (para relatar bugs). |
