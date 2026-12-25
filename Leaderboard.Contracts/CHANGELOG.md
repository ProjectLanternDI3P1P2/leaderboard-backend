# Changelog

## [6.0.0](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/compare/leaderboard-contracts-v5.0.0...leaderboard-contracts-v6.0.0) (2026-12-25)


### Added

* **contracts:** publish typed collection payloads and validate exact effect values ([88e60ec](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/88e60ec5f6f6a8b7c012d5b1c422ea8da0f229ad))
* **statistics:** validate native contracts and reconcile achievement evidence ([3ffaedb](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/3ffaedbcb5a487e52ed026ba81aefce16b691abc))

## [5.0.0](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/compare/leaderboard-contracts-v4.0.0...leaderboard-contracts-v5.0.0) (2026-12-24)


### Added

* **leaderboard:** project session, catalogue and private wallet statistics ([d20dd4f](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/d20dd4fd5629b2cd041f4137b7a944e1941e9643))
* **leaderboard:** project session, catalogue and private wallet statistics ([7c70e63](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/7c70e63df8f90b8a551007cd1e7da9ac00b63a2c))
* **leaderboard:** publier les scores confirmés, les périodes et 23 succès par héros ([d1a0a52](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/d1a0a52bb9e929a45b3f1b88420ca12143b601c8))
* **leaderboard:** publish verified combat scores, periods and hero achievements ([8887861](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/888786130672da871aba66bf72b668f78c6353a6))
* **leaderboard:** rapprocher les preuves des 126 statistiques et 13 succès du lot C ([6e4e227](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/6e4e2272c1c4527b142553e051d7b26c0f8594c9))
* **leaderboard:** reconcile combat, exploration and inventory evidence for advanced achievements ([10a4f82](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/10a4f825e6d617164e01389229a54ef282fc98da))
* **progression:** retain combat XP receipts, decisions and curve versions ([84bc66f](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/84bc66f7025a24b9c40063851e6b6e5b4f10bda5))
* **warehouse:** retain statistics facts and XP evidence (lot A) ([85ac883](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/85ac88318cbbf32a8c79db21340c73551b093eab))


### Fixed

* clear the open SonarCloud issues ([88d934a](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/88d934aa0b9f345d87eda4d8a460949ba4b88849))


### Changed

* **contracts:** split the validation of a game event message ([51cbb47](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/51cbb476cbbbf6ac877b96e23a0d04d111929e94))
* **leaderboard:** share field definitions across evidence records ([e7869e9](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/e7869e90e10d347621066a73babcd2a975e38e20))

## [4.0.0](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/compare/leaderboard-contracts-v3.0.0...leaderboard-contracts-v4.0.0) (2026-12-20)


### Added

* **leaderboard:** group runs and hero rank gRPC ([84ff121](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/84ff1212c50d92b9f342fddee2ab50b94a50a33b))
* **leaderboard:** publish the rank contract ([2a8884b](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/2a8884b99c9fb00674d171dc10231887a7aca0a8))


### Fixed

* **leaderboard:** reconcile multiplayer with current dev contracts and tests ([9790c5e](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/9790c5e84eb232502d8f0ee3ed60707ee4158722))

## [3.0.0](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/compare/leaderboard-contracts-v2.0.0...leaderboard-contracts-v3.0.0) (2026-12-18)


### Added

* **player:** delete account ([1e4ac05](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/1e4ac05a78efb231d3a69ba7462ee16f6ce0bc2d))

## [2.0.0](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/compare/leaderboard-contracts-v1.0.0...leaderboard-contracts-v2.0.0) (2026-12-10)


### Added

* **collection:** archive les événements bruts ([5a77dff](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/5a77dff7df28bc1538465ddfd7bcee1c0867be27))
* **contracts:** partage le package NuGet ([8f65b7e](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/8f65b7ed6cb70a46b5270175e5e24322924aa823))
* **events:** fusionne contrats et stockage ([de8255d](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/de8255d3c031407fa8edf57466c00d9c71c50e09))
* **events:** intégrer contrats, archivage et warehouse (reprise de [#19](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/issues/19)) ([4384c92](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/4384c922dbc0e3c33994ea130d068e36053671f5))


### Fixed

* **ci:** restore package authentication and publication ([632b743](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/632b743b138ef58bd4023b600872e16d90964283))


### Changed

* **service:** rename combat service to leaderboard ([8385a1f](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/8385a1f6050dfbf5bafec0ea608471042ee651af))
* **service:** rename combat service to leaderboard ([c805e9d](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/commit/c805e9d02b18bf442e5ec1752ccc0842d558da95))
