# Changelog

## [2.10.2](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/compare/v2.10.1...v2.10.2) (2026-12-29)


### Fixed

* **deps:** promote stable contracts to main (67cc597f96) ([7fe7b27](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/7fe7b27d6734d758d65ba80030cb74fefc97aba7))
* **deps:** promote stable contracts to main (67cc597f96) ([d3a0741](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/d3a0741cb985f3cfbc5e56e6fbc8826443a406f3))

## [2.10.1](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/compare/v2.10.0...v2.10.1) (2026-12-26)


### Fixed

* **leaderboard:** serve statistics and achievements in English ([0082b5c](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/0082b5c9192d2d0086e2d16fbac263367a1305ea))
* **statistics:** distinguish missing data from confirmed absence ([453cbad](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/453cbad8f318cf1140c669952d3320ebf868e083))


### Changed

* **statistics:** match explorer readings by metric key ([57d199c](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/57d199c9a745d119e8fa2d9291e12ed00947f920))
* **statistics:** remove explorer metric numbers ([34ee151](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/34ee1516630d59bf8420d5ce6329861ab0511ccf))
* **statistics:** use catalogue labels for score and breakdowns ([038611f](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/038611f6c274b8ee790d3cb4f6e978990536c76a))

## [2.10.0](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/compare/v2.9.0...v2.10.0) (2026-12-25)


### Added

* **ci:** gate releases and coordinate approved contract pull requests ([fa73468](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/fa73468cd6a7a4609db52cda55a955653103df11))
* **ci:** reconcile reviewed contract changes and verify release artifacts ([d1f7d48](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/d1f7d48b54efc314603a714011fc56ec7f917f1c))
* **contracts:** automatiser le cycle des contrats de leaderboard ([e37ab2c](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/e37ab2c3f2cf23d2f3c08b9c8c97bcc202293b97))
* **contracts:** generate dependencies and enable delivery gates in leaderboard ([f7fd22b](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/f7fd22b8f42098cfae909ec24dcdfece5fad9b77))


### Fixed

* **ci:** validate generated paths and preserve formatting across versions ([181ea10](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/181ea107a452fd1a41ebcc987163c2bf23cd8d86))
* **ci:** validate generated paths and preserve formatting across versions ([d7810f6](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/d7810f67613f922c164fbb61c94999ebc74c678c))

## [2.9.0](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/compare/v2.8.0...v2.9.0) (2026-12-25)


### Added

* **contracts:** publish typed collection payloads and validate exact effect values ([88e60ec](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/88e60ec5f6f6a8b7c012d5b1c422ea8da0f229ad))
* **leaderboard:** expose 312 private statistics and all 36 achievement targets ([be60c80](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/be60c8064045af6e5c90751e343858027502f12d))
* **leaderboard:** publish 312 statistics and 100 hero and account achievements ([4a324c6](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/4a324c63064c6a6b1e9f61f5034c247fe0931c7d))
* **leaderboard:** publish separate hero, class and account achievements ([eefbfe3](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/eefbfe3ce6b56a06839801b377ddb3a77bd65219))
* **statistics:** validate native contracts and reconcile achievement evidence ([3ffaedb](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/3ffaedbcb5a487e52ed026ba81aefce16b691abc))


### Fixed

* **ci:** allow GitHub to validate the shared contract maintenance jobs ([2d75e86](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/2d75e867cceaf1d0cb8068b3084dee513b1e9953))
* **ci:** unblock contract dependency updates on dev ([ad5cf78](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/ad5cf78207180129c6dd4dc4f046b09ef3a6c6e7))
* **contracts:** identify the five official repositories even when forked from the template ([c55d94a](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/c55d94ad32fe62dcf4739ed56910bec281dc3e66))
* **leaderboard:** detect hero renames between games ([bf50c8c](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/bf50c8cf316b5fc1e6154fffe50b3fc16e493354))
* **leaderboard:** refresh rankings after a hero rename ([17b24dd](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/17b24dd3b35ebdf8d396ef72d2f787ffc7f9c029))
* **ranking:** mask other accounts and verify simulated results stay out of scoring ([040c5ca](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/040c5cae163d0910608dbf24b9a55159bd93aa8b))
* **warehouse:** reconcile coverage, progression and achievement evidence ([94c4091](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/94c409183c95a7f8df250575f169d0857f3aead9))

## [2.8.0](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/compare/v2.7.0...v2.8.0) (2026-12-24)


### Added

* **leaderboard:** project session, catalogue and private wallet statistics ([d20dd4f](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/d20dd4fd5629b2cd041f4137b7a944e1941e9643))
* **leaderboard:** project session, catalogue and private wallet statistics ([7c70e63](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/7c70e63df8f90b8a551007cd1e7da9ac00b63a2c))
* **leaderboard:** publier les scores confirmés, les périodes et 23 succès par héros ([d1a0a52](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/d1a0a52bb9e929a45b3f1b88420ca12143b601c8))
* **leaderboard:** publish verified combat scores, periods and hero achievements ([8887861](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/888786130672da871aba66bf72b668f78c6353a6))
* **leaderboard:** rapprocher les preuves des 126 statistiques et 13 succès du lot C ([6e4e227](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/6e4e2272c1c4527b142553e051d7b26c0f8594c9))
* **leaderboard:** reconcile combat, exploration and inventory evidence for advanced achievements ([10a4f82](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/10a4f825e6d617164e01389229a54ef282fc98da))
* **progression:** retain combat XP receipts, decisions and curve versions ([84bc66f](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/84bc66f7025a24b9c40063851e6b6e5b4f10bda5))
* **warehouse:** retain actor facts and publish coverage-aware statistics ([dee808e](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/dee808e3acb4aedf0fa1933fd837fbd4086926d7))
* **warehouse:** retain statistics facts and XP evidence (lot A) ([85ac883](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/85ac88318cbbf32a8c79db21340c73551b093eab))


### Fixed

* clear the open SonarCloud issues ([88d934a](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/88d934aa0b9f345d87eda4d8a460949ba4b88849))
* **leaderboard:** require confirmed creation dates and verify rule migration ([52c6c17](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/52c6c17c066b5ff042bc49c029401314a15ea94a))


### Performance

* **leaderboard:** initialize planner statistics for the active history pointer ([8af2d28](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/8af2d28e8688d3e65dcc7250239558643bcaaae5))
* **ledger:** return the concrete task type when locking ([5a5efc1](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/5a5efc1f6daf6e95465f4aeab38c98c8ab7d8649))
* **ranking:** reuse the web JSON options when reading teammates ([236adcb](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/236adcbc601b419f7a6d08f8896b584296e2e85b))
* **seeding:** build the sample key with string.Create ([29fe752](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/29fe75291fe86cf1f1fa29681b39b1d64813e912))
* **warehouse:** skip the rebuild log arguments when information logs are off ([a9a7e78](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/a9a7e78d4cf25a27722aa61400f9a8ca4a1faca2))


### Changed

* **api:** bind the user id header instead of reading the raw request ([9304a86](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/9304a8658272e98b1906646fd2d0a4feb0ac338e))
* **api:** use the framework constant for the problem details media type ([bb6d0ca](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/bb6d0ca1a45c511384a989085a0e9a4a3927608a))
* **contracts:** split the validation of a game event message ([51cbb47](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/51cbb476cbbbf6ac877b96e23a0d04d111929e94))
* **health:** build the readiness probe address from its parts ([a0c966d](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/a0c966dd975b83f77b2a15487ec80f2058f44968))
* **leaderboard:** share field definitions across evidence records ([e7869e9](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/e7869e90e10d347621066a73babcd2a975e38e20))
* **ranking:** build a demo run in its own method, without nested ternaries ([e1f9fdf](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/e1f9fdf3e53c7616380340949cf68f1fedb8ff9a))
* **ranking:** group the page filters in a HeroRankingRequest ([1a2fdc5](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/1a2fdc55cc7b5daac2799a1964c2cf28397099f9))
* **ranking:** group the paging parameters of the ranking endpoint ([4510643](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/4510643ac9b6e92a73a8db921e3e69d43209ae03))
* **ranking:** rename ConsolidatedAt so that RankingData no longer shadows it ([58c8da3](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/58c8da3d1ec1f8c9d8262793cd1e9834bf6ea5e6))
* **ranking:** rename Rank so that nested records no longer shadow it ([1591c7d](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/1591c7d9de36a0e4ae8e934854eedd172ba369e7))
* **ranking:** take the cancellation token after the paging parameters ([f2fa72c](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/f2fa72c143e28ba1aa078151fe2dc7c0ec4b479d))
* **seeding:** split the demo hero seeding, without nested ternaries ([8b69751](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/8b6975147a0c0893eeaa5c284b1c69f01b36607b))
* **statistics:** drop the redundant null check on the warehouse state ([7ac62e2](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/7ac62e2f3ffca87305ef8d0bdd8898d467868c55))
* **warehouse:** combine the Npgsql array type on its integer values ([353aabb](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/353aabbf903ba0df91b318c2a98ee7dea3bf570d))
* **warehouse:** name the generation id parameter once ([8ee9baf](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/8ee9bafe2fae3c24480b406046d9ae83948e9bc8))

## [2.7.0](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/compare/v2.6.0...v2.7.0) (2026-12-20)


### Added

* **leaderboard:** count group runs and solo runs ([abd1c81](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/abd1c81385aec1c4dcf00da846f2207db85c3cbf))
* **leaderboard:** filter the run history by party ([c4559f2](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/c4559f2ce6e501f59172df278c7be9e2f4243c22))
* **leaderboard:** group runs and hero rank gRPC ([84ff121](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/84ff1212c50d92b9f342fddee2ab50b94a50a33b))
* **leaderboard:** publish the rank contract ([2a8884b](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/2a8884b99c9fb00674d171dc10231887a7aca0a8))
* **leaderboard:** read hero ranks and the party of each run ([234f16e](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/234f16e52ff9747ef0fb7f24c7d89de8f7c63f3f))
* **leaderboard:** read the size of a run from its start event ([85ef12a](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/85ef12adf7bbb8d91c045344b525ffc9f9301728))
* **leaderboard:** serve the rank of a hero over internal gRPC ([b948594](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/b94859460a309e38ce1031ad925c2403f22236cc))
* **leaderboard:** store the group and solo counters ([805b8c2](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/805b8c26fc8727910d0469676b8a947b5b58f622))


### Fixed

* **leaderboard:** reconcile multiplayer with current dev contracts and tests ([9790c5e](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/9790c5e84eb232502d8f0ee3ed60707ee4158722))

## [2.6.0](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/compare/v2.5.0...v2.6.0) (2026-12-18)


### Added

* **player:** delete account ([1e4ac05](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/1e4ac05a78efb231d3a69ba7462ee16f6ce0bc2d))

## [2.5.0](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/compare/v2.4.0...v2.5.0) (2026-12-18)


### Added

* **leaderboard:** serve the live XP of heroes ([2cf0def](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/2cf0def106d81ef7958be961cdfc54ab8105e883))
* **leaderboard:** serve the live XP of heroes ([c4317ed](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/c4317edc8833cba31b3e3144f1a3b97b46dd47f9))

## [2.4.0](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/compare/v2.3.0...v2.4.0) (2026-12-17)


### Added

* **leaderboard:** allow an explicit demo ranking in development ([4b7cc36](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/4b7cc36fee7b9db689d6a76cc6cdd42e6ef87ae7))
* **leaderboard:** allow an explicit demo ranking in development ([60eafcb](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/60eafcb3325881ee7b8d195a021166b9d06d8e41))
* **leaderboard:** publish anonymous player profiles and run history ([63a290b](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/63a290b68d811d3fc5ebde236ea78f4d9340ddcd))
* **leaderboard:** publish anonymous player profiles and run history ([f700e00](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/f700e008a5c83c8f6ab69140929d51ed5e661a8e))
* **leaderboard:** serve player profiles and paginated dungeon run history ([5592e13](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/5592e1302a6aff1393f55d4c7bb6ff7c57e95fe5))
* **leaderboard:** serve player profiles and paginated dungeon run history ([a876808](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/a87680845ba794935974917526bda6f622154182))

## [2.3.0](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/compare/v2.2.0...v2.3.0) (2026-12-16)


### Added

* **leaderboard:** publish weighted hero scores and catalogue sorts ([992fd22](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/992fd2277292d357b4a8fa052dca60bdd33e7920))
* **leaderboard:** publish weighted scores and catalogue sorts ([5101dda](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/5101ddab79f9dc27059f65e7e726e3a9b76b95f7))
* **warehouse:** consolidate hero results when a dungeon run ends ([010ac4d](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/010ac4d3868f70ccd477ed3c29161730d2762cc2))
* **warehouse:** consolidate hero results when a dungeon run ends ([88db253](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/88db253f9190f4945a5ec0ca5864ae9a79130c12))
* **warehouse:** consolidate new receipts from the published snapshot ([510b7fd](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/510b7fdbd56929dfb8957a30485c666ad5514c03))
* **warehouse:** unlink deleted heroes when publishing rankings ([d34457d](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/d34457d2629f5bedf23582fb625b95b7c4df8c38))
* **warehouse:** unlink deleted heroes when publishing rankings ([e6c4a4b](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/e6c4a4be36263194b352c2da32853c94157a2007))


### Fixed

* **deps:** fix conflict ([7444bd0](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/7444bd02da5043e57eb21b4645a1fef94447b0ab))
* **leaderboard:** keep lifetime scores and legacy checkpoints consistent ([cf2d356](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/cf2d3569edbed53b72d27ba0f6a9affd5d1350d3))
* **leaderboard:** resolve Player identity for personal class rankings ([7ff31f9](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/7ff31f9f4bd2c9372b80392fcc4388ecc8e355ba))
* **leaderboard:** resolve Player identity for personal class rankings ([2b67b19](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/2b67b191bc3b4c64cf0b1ff2166605edbb82bbd9))
* **leaderboard:** use the configured Player gRPC endpoint only ([9df27c2](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/9df27c234e9235f8a249027e41495d37b1730f41))
* **warehouse:** propagate cancellation and preserve SQL task results ([5b35a46](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/5b35a46701629baf8ee5f16d5f9f14aaa699f70a))


### Performance

* **warehouse:** probe the applied message index for each terminal receipt ([e08eefe](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/e08eefe19085b01da3d8720e0d46103eeca49295))

## [2.2.0](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/compare/v2.1.0...v2.2.0) (2026-12-15)


### Added

* **progression:** credit combat XP and publish persisted level transitions ([a92cb8e](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/a92cb8ea2014231db473f5d99000d592af921bde))
* **progression:** credit combat XP and rank heroes with real levels ([b0d2f4c](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/b0d2f4cb4b56bf9e004f4b3680153011629b3628))
* **ranking:** rank named heroes from persisted dungeon XP ([acfa308](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/acfa308f2e19ce35e8f904c3966b8b6b4d529744))

## [2.1.0](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/compare/v2.0.0...v2.1.0) (2026-12-15)


### Added

* **leaderboard:** collect and project Player lobby activity ([8f66488](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/8f664889311dccd6ac687178db9c134a14efd9c8))
* **leaderboard:** project dungeon starts per hero ([1e6e549](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/1e6e549ffe180309a534b071563e62bcf552adb6))
* **leaderboard:** project dungeon starts per hero ([a087b27](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/a087b2713a30f21ce1c421bee9f54190322b63ba))
* **leaderboard:** project lobby joins per owned hero ([e65d9ea](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/e65d9ea8583d59cf203e890e52cfbf7ebc3df450))


### Fixed

* **collector:** consume provisioned RabbitMQ topology read-only ([92fb28b](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/92fb28b1e25d4ef280f955d1d090c7053a637cf5))
* **collector:** support authorized broker exchange routing ([c140b0c](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/c140b0cc0cb881ccc090187b1807fe3a53d5a4db))


### Changed

* **leaderboard:** share hero counter projections ([27b8caf](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/27b8cafe7a1d339c89bf4ccf5bc699be7f5060af))

## [2.0.0](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/compare/v1.2.0...v2.0.0) (2026-12-09)


### ⚠ BREAKING CHANGES

* **contracts:** release protobuf contracts independently

### Added

* add ef core migration tooling ([b3abca4](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/b3abca46187ee86de0eda40e2da4ef26ef68e275))
* add ef core migration tooling ([e62b3f1](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/e62b3f12e77dce1622db927db6ad55cceaf05166))
* **api:** expose warehouse rebuilds, player statistics and league table ([a7c4e55](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/a7c4e554fcfb110539f3cbde84af9820b665196e))
* **application:** rebuild the warehouse from the raw event store ([d18af29](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/d18af29788d1e130a21ef998265fde1493392958))
* **collection:** archive les événements bruts ([5a77dff](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/5a77dff7df28bc1538465ddfd7bcee1c0867be27))
* consume published contract packages ([490d84f](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/490d84f78706dcbcbe5fbafbb17155eb066a80a7))
* consume published contract packages ([09f629d](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/09f629d664cd3a60f6186317840a4a3b656f27fc))
* **contracts:** partage le package NuGet ([8f65b7e](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/8f65b7ed6cb70a46b5270175e5e24322924aa823))
* **contracts:** publish protobuf package ([5df7049](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/5df7049dcb876f7f821bc58759f0fef43d7e6ec6))
* **contracts:** release protobuf contracts independently ([d7cefcb](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/d7cefcb8b517075887b9f33c90c4262bac64a212))
* **database:** migrate and seed development data ([106e5c1](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/106e5c10a13fee3efd178a4734db630c471ead8f))
* **domain:** model warehouse generations and rebuilds ([73d3579](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/73d3579ff46e741af0f10961aed7bb30c52b9453))
* enforce command transaction boundary ([4096387](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/40963875235dde96cbfbe0d22352baf86f1d5255))
* enforce command transaction boundary ([8bbedf6](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/8bbedf6877115ad15cc7455e50cf2946f1c05750))
* **events:** add Mongo raw event store ([98ff8ea](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/98ff8ea9a0451f392df2b5a7f3b39bf0569948f6))
* **events:** create the raw event collection at development startup ([2f8fddd](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/2f8fdddf4cba1d80643ff022b5bc0b6534e48484))
* **events:** define RawEvent model and IRawEventStore ([2a1f7fc](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/2a1f7fca109003e59f01e7a341084a4176e28321))
* **events:** fusionne contrats et stockage ([de8255d](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/de8255d3c031407fa8edf57466c00d9c71c50e09))
* **events:** intégrer contrats, archivage et warehouse (reprise de [#19](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/issues/19)) ([4384c92](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/4384c922dbc0e3c33994ea130d068e36053671f5))
* **events:** read mongo connection string from ConnectionStrings ([e7777f3](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/e7777f3d5cb8887c6364ed890d248bf0faf950bb))
* filtrer et trier le classement sans connexion ([039a618](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/039a618484c935bb7ff07fd7cb1cce6323c19a4d))
* **grpc:** add infrastructure player client ([00a2531](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/00a2531a16d93773e7bed45485eefc608314030a))
* **grpc:** expose player service internally ([b374c80](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/b374c80622924deaa333dabc33f350175f8b1e88))
* **grpc:** propagate correlation IDs ([6249dc5](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/6249dc5524b2ce1ba5413736f200f823fcfb7fa6))
* **leaderboard:** compare ranks against the previous period ([679f410](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/679f4105b02bc5ad8e906bfdc007e0bb55a26196))
* **leaderboard:** project consolidated hero rankings ([d944254](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/d944254ba1c084baa5d5094ee31e5ed624e10754))
* **leaderboard:** schedule rebuilds when new events arrive ([1f5a43c](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/1f5a43c6fc489392f6b2db4afce5ce44d6cd1048))
* **leaderboard:** seed ranking periods and historical hero scores ([118db88](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/118db8896a2fcb730b6176b591a90a274c92160c))
* **leaderboard:** support controls on public rankings ([92ebbf5](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/92ebbf54c07954e3b3bdc526581b6615d6189c7e))
* **logging:** emit structured container logs ([8191df0](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/8191df039e2ac4b8f035a47db57e06a37fbe97af))
* **logging:** emit structured JSON container logs ([47ecffb](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/47ecffbfd8ed0d6ca343fbe2106f7770e658a3b5))
* **messaging:** persist received events before ack ([16d53b5](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/16d53b5f4599686f3591de4c67b7a2d1d677c678))
* **migrations:** add migration-only command for GitOps jobs ([441be7d](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/441be7db11f1ce238158aa161b6a65a473ab62d7))
* **migrations:** add migration-only command for GitOps jobs ([06a3438](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/06a3438067a0c7b5a2b09dcefb67493c93da26ef))
* Mise en place d'un exemple de service GRPC client et serveur ([550c759](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/550c759e0f5de9d7d8cebb07b2f489016918cb07))
* **openapi:** persist user ID in Scalar ([7a028a6](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/7a028a64f7db4678b8dde620ffb758b61501385b))
* persist seeded hero statistics in leaderboard ([56e5c76](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/56e5c76794ab412cc3dc328a339e435a3375411d))
* **persistence:** store and rebuild warehouse generations in PostgreSQL ([a874bd8](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/a874bd8b9c2331520e7ce44ec5620e2bf1900036))
* project consolidated hero rankings (US [#368](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/issues/368)) ([2b3295d](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/2b3295d2502e42162d4ed82a7844d0ffd1d596ab))
* publish player created events through RabbitMQ ([40727b6](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/40727b6125a422e1cbbeefaab2d17520c4ce2650))
* publish player created events through RabbitMQ ([cccf22e](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/cccf22eebfad251aee42150c4ba83fea8879c20c))
* route leaderboard API by service prefix ([77ee995](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/77ee995a0fcbd3b31f825fe7c88b78d10a297782))
* seed development hero rankings and expose ranking API ([373b844](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/373b844dccd2c08006359b819504e0a7c9b82823))
* seed development hero rankings and statistics ([01346c5](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/01346c5ed1de7a936d72993f24a60fcc358debcb))
* separate package and local Docker builds ([3c70757](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/3c70757b9b94a148d23ee92377fbb3a9f4384dd1))
* separate package and local Docker builds ([aa95e19](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/aa95e19cabee8c7e9f318d5ca82593718665abe4))
* **template:** complete database and integration examples ([dfbf560](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/dfbf56055d7bb360c6defdd8a301a5ddd194f08d))


### Fixed

* address the Sonar findings in the presentation and domain layers ([#13](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/issues/13)) ([9e6d9bf](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/9e6d9bfb105c393a2ae62989da2f98ba52cf7774))
* align leaderboard ownership and routing with Player ([c3eacd9](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/c3eacd9097626382f15b392cacbf404ce085f31c))
* align seeded leaderboard heroes with Player IDs ([c56c485](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/c56c485fb72154badadd6aa98148d0123dc1ac68))
* assign seeded heroes to the demo account only ([69d1a40](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/69d1a404d98e784d885edc2030c7a18185639d49))
* **cd:** promote the leaderboard application ([5392a2e](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/5392a2e59afaf2972249dd0c5b5d6105a3166d0b))
* **cd:** promote the leaderboard application ([d23570b](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/d23570b66e50c8b37dd1023b76892de3be0dd96d))
* **cd:** publish images through groupe7 Harbor domain ([65ab975](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/65ab975859b9f3b950a094ff1f0a7e6e78d4e2b6))
* **cd:** publish through private Harbor 10.4.111.200:18443 ([15a328a](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/15a328adf6a246365a29b0ee3176b8f49e14df0a))
* **cd:** publish through private Harbor endpoint ([72a4bf4](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/72a4bf489fba9a98b4e1d3c798e1299d0be4e9d4))
* **cd:** use shared workflow with new Harbor endpoint ([92323b0](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/92323b05ea3bf72fb6baa5283cafaf91b58f57b5))
* **cd:** use the shared workflow that signs before any pull ([be9d977](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/be9d9775a6da53f25766ef6081d2a339b4528417))
* **cd:** use the shared workflow that signs before any pull ([4f0fbb2](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/4f0fbb2b7e4e29b81b660aca06f860bd9554b408))
* **ci:** account for warehouse state and require broker credentials ([6952e67](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/6952e670330cbf43cd8f8df18d3ab02642ae252e))
* **ci:** grant package access to reusable workflows ([8e2a37a](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/8e2a37a5ed92ea5d311d892b8c4c381364e6e162))
* **ci:** initialize runner NuGet configuration ([8acbc2e](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/8acbc2ee99b184919369de17fe484d061cb63212))
* **ci:** keep Mongo test credentials out of the connection string ([eca5e1a](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/eca5e1a7b1aa7107756253c7eee049d675817041))
* **ci:** keep NuGet credentials out of Sonar analysis ([2b3c0d3](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/2b3c0d305cb2b65c9ce2c013837d98d937df3b2a))
* **ci:** keep NuGet credentials outside repository ([f02f79b](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/f02f79bd86befe73e05bdf2819c04dda6f1e442e))
* **ci:** pin reusable workflow revision ([48042c8](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/48042c82edbeaeba5daa7e75730e63c1a032bbfc))
* **ci:** provision PostgreSQL for Sonar tests ([1d00b61](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/1d00b614297738f8366eef71d9652f30a53da04d))
* **ci:** restore package authentication and publication ([632b743](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/632b743b138ef58bd4023b600872e16d90964283))
* **ci:** use runner NuGet configuration ([795b7df](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/795b7df10958f8a811f11ec5318ca70a3e78264d))
* **config:** isolate development service settings ([5093b9b](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/5093b9bedef6c8dbb18660ee728549addd67afe1))
* **database:** retain migration workflow ([9498065](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/94980659d238d4b6d835c839bedbd1f9601e5035))
* **docker:** force build platform to linux/amd64 ([44a1ba3](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/44a1ba3e33b0dcfdba207dc493bfafd7fa03989a))
* **docker:** force build platform to linux/amd64 ([3e0690e](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/3e0690e765de72465c7be722a512a8c6e5b69dd0))
* **docker:** include dockerignore in application project ([7712bcb](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/7712bcb44e6699fa965cc4fe6eaaefacbe0afd06))
* **integration:** configure leaderboard test database ([f070937](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/f07093736f588d202a158a75186433be88d14b63))
* **leaderboard:** rank heroes in the selected order ([81ad33e](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/81ad33e3bc0eea6304f08c1a7ccaa281247e9b4c))
* **leaderboard:** redact account IDs from public rankings ([1afd428](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/1afd4284bebff203ef243713b1bb185cec9baa9e))
* **leaderboard:** roll over XP at the next level ([060127c](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/060127c3fc1d4adc5496f18a60f991599e9e5a61))
* **leaderboard:** seed fractional demo win rates ([7f83967](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/7f8396783283b9f3f16192571c52a66468f35a87))
* make the Docker image build, and add a compose stack to run it ([#14](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/issues/14)) ([aa20e81](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/aa20e81a4f3f695e4dd66f2a9e648bf4e29869b3))
* **messaging:** bind only the progression exchange outside local compose ([b72679a](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/b72679a07eb63fefbbd3b577cdd438910f7c4fd1))
* **messaging:** bind the raw event queue to every producer exchange ([5ece8f6](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/5ece8f6d9954e496e26e1112dead07398d6122b1))
* **messaging:** register the raw event batch processor ([34aed8b](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/34aed8b22e794bb1c15cd6b4b12ce7b12b232330))
* probe readiness without a shell in local containers ([674a278](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/674a278c7e1ff92ac55cfedb7fd2b3e94a88d29c))
* remove duplicate player ownership ([7c3bba0](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/7c3bba04ae668e93977e75a521de63545106e818))
* require trusted identity and realm role for rebuilds ([7e1090e](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/7e1090e30d3e927f75422d3546bbd20173b6f125))
* run the container as the unprivileged app user ([#8](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/issues/8)) ([894be3f](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/894be3fe28e64218726b2dbc2e2bccb7efb9846b))
* **seeding:** derive demo ranking samples from a stable hash ([d4af947](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/d4af947dd9542114e709bcaf88842339e6db2373))
* **tests:** allow read-only event checks in the append-only contract ([e00ac9f](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/e00ac9f499a38a1dc05552a72af916b27fbed327))


### Changed

* **docker:** update Dockerfile for Leaderboard ([f1c2af2](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/f1c2af2a174f5302eba2f1658295010c018b164d))
* **events:** name repeated mongo schema literals ([f261235](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/f26123592fa97f55ec7a8783a3db430ce5e1a232))
* isolate and test the readiness probe ([947a249](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/947a24936d23985c65b764366fd15b7ff284463b))
* **leaderboard:** remove the hero facts endpoint ([ac571e1](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/ac571e1fafd0df958746399c345de428e2291641))
* **service:** rename combat service to leaderboard ([8385a1f](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/8385a1f6050dfbf5bafec0ea608471042ee651af))
* **service:** rename combat service to leaderboard ([c805e9d](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/c805e9d02b18bf442e5ec1752ccc0842d558da95))
* use command marker for transaction boundary ([b693cee](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/b693cee1f1e1fad8d32890b5e61da572174ad6ff))

## [1.2.0](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/compare/v1.1.0...v1.2.0) (2026-11-24)


### Added

* **api:** expose warehouse rebuilds, player statistics and league table ([a7c4e55](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/a7c4e554fcfb110539f3cbde84af9820b665196e))
* **application:** rebuild the warehouse from the raw event store ([d18af29](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/d18af29788d1e130a21ef998265fde1493392958))
* **collection:** archive les événements bruts ([5a77dff](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/5a77dff7df28bc1538465ddfd7bcee1c0867be27))
* consume published contract packages ([490d84f](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/490d84f78706dcbcbe5fbafbb17155eb066a80a7))
* consume published contract packages ([09f629d](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/09f629d664cd3a60f6186317840a4a3b656f27fc))
* **contracts:** partage le package NuGet ([8f65b7e](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/8f65b7ed6cb70a46b5270175e5e24322924aa823))
* **database:** migrate and seed development data ([106e5c1](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/106e5c10a13fee3efd178a4734db630c471ead8f))
* **domain:** model warehouse generations and rebuilds ([73d3579](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/73d3579ff46e741af0f10961aed7bb30c52b9453))
* **events:** add Mongo raw event store ([98ff8ea](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/98ff8ea9a0451f392df2b5a7f3b39bf0569948f6))
* **events:** create the raw event collection at development startup ([2f8fddd](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/2f8fdddf4cba1d80643ff022b5bc0b6534e48484))
* **events:** define RawEvent model and IRawEventStore ([2a1f7fc](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/2a1f7fca109003e59f01e7a341084a4176e28321))
* **events:** fusionne contrats et stockage ([de8255d](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/de8255d3c031407fa8edf57466c00d9c71c50e09))
* **events:** intégrer contrats, archivage et warehouse (reprise de [#19](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/issues/19)) ([4384c92](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/4384c922dbc0e3c33994ea130d068e36053671f5))
* **events:** read mongo connection string from ConnectionStrings ([e7777f3](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/e7777f3d5cb8887c6364ed890d248bf0faf950bb))
* **grpc:** propagate correlation IDs ([6249dc5](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/6249dc5524b2ce1ba5413736f200f823fcfb7fa6))
* **messaging:** persist received events before ack ([16d53b5](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/16d53b5f4599686f3591de4c67b7a2d1d677c678))
* **migrations:** add migration-only command for GitOps jobs ([441be7d](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/441be7db11f1ce238158aa161b6a65a473ab62d7))
* **migrations:** add migration-only command for GitOps jobs ([06a3438](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/06a3438067a0c7b5a2b09dcefb67493c93da26ef))
* **openapi:** persist user ID in Scalar ([7a028a6](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/7a028a64f7db4678b8dde620ffb758b61501385b))
* **persistence:** store and rebuild warehouse generations in PostgreSQL ([a874bd8](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/a874bd8b9c2331520e7ce44ec5620e2bf1900036))
* route leaderboard API by service prefix ([77ee995](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/77ee995a0fcbd3b31f825fe7c88b78d10a297782))
* separate package and local Docker builds ([3c70757](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/3c70757b9b94a148d23ee92377fbb3a9f4384dd1))
* separate package and local Docker builds ([aa95e19](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/aa95e19cabee8c7e9f318d5ca82593718665abe4))
* **template:** complete database and integration examples ([dfbf560](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/dfbf56055d7bb360c6defdd8a301a5ddd194f08d))


### Fixed

* align leaderboard ownership and routing with Player ([c3eacd9](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/c3eacd9097626382f15b392cacbf404ce085f31c))
* **cd:** promote the leaderboard application ([5392a2e](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/5392a2e59afaf2972249dd0c5b5d6105a3166d0b))
* **cd:** promote the leaderboard application ([d23570b](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/d23570b66e50c8b37dd1023b76892de3be0dd96d))
* **cd:** publish images through groupe7 Harbor domain ([65ab975](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/65ab975859b9f3b950a094ff1f0a7e6e78d4e2b6))
* **cd:** publish through private Harbor 10.4.111.200:18443 ([15a328a](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/15a328adf6a246365a29b0ee3176b8f49e14df0a))
* **cd:** publish through private Harbor endpoint ([72a4bf4](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/72a4bf489fba9a98b4e1d3c798e1299d0be4e9d4))
* **cd:** use shared workflow with new Harbor endpoint ([92323b0](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/92323b05ea3bf72fb6baa5283cafaf91b58f57b5))
* **ci:** account for warehouse state and require broker credentials ([6952e67](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/6952e670330cbf43cd8f8df18d3ab02642ae252e))
* **ci:** grant package access to reusable workflows ([8e2a37a](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/8e2a37a5ed92ea5d311d892b8c4c381364e6e162))
* **ci:** initialize runner NuGet configuration ([8acbc2e](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/8acbc2ee99b184919369de17fe484d061cb63212))
* **ci:** keep Mongo test credentials out of the connection string ([eca5e1a](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/eca5e1a7b1aa7107756253c7eee049d675817041))
* **ci:** keep NuGet credentials out of Sonar analysis ([2b3c0d3](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/2b3c0d305cb2b65c9ce2c013837d98d937df3b2a))
* **ci:** keep NuGet credentials outside repository ([f02f79b](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/f02f79bd86befe73e05bdf2819c04dda6f1e442e))
* **ci:** pin reusable workflow revision ([48042c8](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/48042c82edbeaeba5daa7e75730e63c1a032bbfc))
* **ci:** provision PostgreSQL for Sonar tests ([1d00b61](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/1d00b614297738f8366eef71d9652f30a53da04d))
* **ci:** restore package authentication and publication ([632b743](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/632b743b138ef58bd4023b600872e16d90964283))
* **ci:** use runner NuGet configuration ([795b7df](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/795b7df10958f8a811f11ec5318ca70a3e78264d))
* **config:** isolate development service settings ([5093b9b](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/5093b9bedef6c8dbb18660ee728549addd67afe1))
* **database:** retain migration workflow ([9498065](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/94980659d238d4b6d835c839bedbd1f9601e5035))
* **docker:** include dockerignore in application project ([7712bcb](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/7712bcb44e6699fa965cc4fe6eaaefacbe0afd06))
* **integration:** configure leaderboard test database ([f070937](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/f07093736f588d202a158a75186433be88d14b63))
* **messaging:** bind only the progression exchange outside local compose ([b72679a](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/b72679a07eb63fefbbd3b577cdd438910f7c4fd1))
* **messaging:** bind the raw event queue to every producer exchange ([5ece8f6](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/5ece8f6d9954e496e26e1112dead07398d6122b1))
* **messaging:** register the raw event batch processor ([34aed8b](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/34aed8b22e794bb1c15cd6b4b12ce7b12b232330))
* probe readiness without a shell in local containers ([674a278](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/674a278c7e1ff92ac55cfedb7fd2b3e94a88d29c))
* remove duplicate player ownership ([7c3bba0](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/7c3bba04ae668e93977e75a521de63545106e818))
* require trusted identity and realm role for rebuilds ([7e1090e](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/7e1090e30d3e927f75422d3546bbd20173b6f125))


### Changed

* **docker:** update Dockerfile for Leaderboard ([f1c2af2](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/f1c2af2a174f5302eba2f1658295010c018b164d))
* **events:** name repeated mongo schema literals ([f261235](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/f26123592fa97f55ec7a8783a3db430ce5e1a232))
* isolate and test the readiness probe ([947a249](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/947a24936d23985c65b764366fd15b7ff284463b))
* **service:** rename combat service to leaderboard ([8385a1f](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/8385a1f6050dfbf5bafec0ea608471042ee651af))
* **service:** rename combat service to leaderboard ([c805e9d](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/c805e9d02b18bf442e5ec1752ccc0842d558da95))
* use command marker for transaction boundary ([b693cee](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/b693cee1f1e1fad8d32890b5e61da572174ad6ff))

## [1.1.0](https://github.com/ProjectLanternDI3P1P2/dotnet-backend-template/compare/v1.0.0...v1.1.0) (2026-09-23)


### Added

* add ef core migration tooling ([b3abca4](https://github.com/ProjectLanternDI3P1P2/dotnet-backend-template/commit/b3abca46187ee86de0eda40e2da4ef26ef68e275))
* add ef core migration tooling ([e62b3f1](https://github.com/ProjectLanternDI3P1P2/dotnet-backend-template/commit/e62b3f12e77dce1622db927db6ad55cceaf05166))
* enforce command transaction boundary ([4096387](https://github.com/ProjectLanternDI3P1P2/dotnet-backend-template/commit/40963875235dde96cbfbe0d22352baf86f1d5255))
* publish player created events through RabbitMQ ([40727b6](https://github.com/ProjectLanternDI3P1P2/dotnet-backend-template/commit/40727b6125a422e1cbbeefaab2d17520c4ce2650))
* publish player created events through RabbitMQ ([cccf22e](https://github.com/ProjectLanternDI3P1P2/dotnet-backend-template/commit/cccf22eebfad251aee42150c4ba83fea8879c20c))

## [1.0.0](https://github.com/ProjectLanternDI3P1P2/dotnet-backend-template/compare/v0.1.1...v1.0.0) (2026-09-22)


### ⚠ BREAKING CHANGES

* **contracts:** release protobuf contracts independently

### Added

* **contracts:** publish protobuf package ([5df7049](https://github.com/ProjectLanternDI3P1P2/dotnet-backend-template/commit/5df7049dcb876f7f821bc58759f0fef43d7e6ec6))
* **contracts:** release protobuf contracts independently ([d7cefcb](https://github.com/ProjectLanternDI3P1P2/dotnet-backend-template/commit/d7cefcb8b517075887b9f33c90c4262bac64a212))
* **grpc:** add infrastructure player client ([00a2531](https://github.com/ProjectLanternDI3P1P2/dotnet-backend-template/commit/00a2531a16d93773e7bed45485eefc608314030a))
* **grpc:** expose player service internally ([b374c80](https://github.com/ProjectLanternDI3P1P2/dotnet-backend-template/commit/b374c80622924deaa333dabc33f350175f8b1e88))
* Mise en place d'un exemple de service GRPC client et serveur ([550c759](https://github.com/ProjectLanternDI3P1P2/dotnet-backend-template/commit/550c759e0f5de9d7d8cebb07b2f489016918cb07))

## [0.1.1](https://github.com/ProjectLanternDI3P1P2/dotnet-backend-template/compare/v0.1.0...v0.1.1) (2026-09-05)


### Fixed

* run the container as the unprivileged app user ([#8](https://github.com/ProjectLanternDI3P1P2/dotnet-backend-template/issues/8)) ([894be3f](https://github.com/ProjectLanternDI3P1P2/dotnet-backend-template/commit/894be3fe28e64218726b2dbc2e2bccb7efb9846b))
