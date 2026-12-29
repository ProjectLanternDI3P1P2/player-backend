# Changelog

## [1.17.1](https://github.com/ProjectLanternDI3P1P2/player-backend/compare/v1.17.0...v1.17.1) (2026-12-29)


### Fixed

* **deps:** promote stable contracts to main (102dff36c0) ([99f2d0c](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/99f2d0c583cbe332d48630748c457aa7b7163fe5))
* **deps:** promote stable contracts to main (102dff36c0) ([b14450d](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/b14450d01d70902b3993002736fcf7f9d3945196))

## [1.17.0](https://github.com/ProjectLanternDI3P1P2/player-backend/compare/v1.16.0...v1.17.0) (2026-12-25)


### Added

* **contracts:** automate contract updates and verify releases in player ([23ed146](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/23ed14638763ffb9521e55b70a06cd8db0d2bb9f))
* **contracts:** automatiser le cycle des contrats de player ([9dda171](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/9dda171716bd063775fdd792d7eb087a8a12b711))
* **player:** let a player rename a hero ([f11c558](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/f11c558b8ac5e8f65ede31e7ac654e1bcb15f287))


### Fixed

* **ci:** allow GitHub to validate the shared contract maintenance jobs ([661ebff](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/661ebff53227b7af39645c5daead157c7dac52bf))
* **ci:** unblock contract dependency updates on dev ([252c5e8](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/252c5e84c1aea8f40bd13855d4a0e9bfd8a0224f))
* **deps:** promote stable contracts to main (9556be3929) ([882b7ce](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/882b7ce9a6513e61a14c2dfd75c9e5a033824ae8))
* **deps:** promote stable contracts to main (9556be3929) ([08dc79a](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/08dc79a04a70d69a2a56dee094e8080865a74e35))
* **player:** publish typed statistics and preserve rank availability ([b58f486](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/b58f486b9a20909bb9c4788e6edbb8c30eab42b4))
* **player:** refresh the lobby roster when a hero is renamed ([bd4a849](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/bd4a849dd6ed83bb88c7808f91603a37d19f58ba))
* **player:** resolve pending matchmaking when anonymizing an account ([b9ce1b4](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/b9ce1b433db9576d5cd9f8b8a98ca0a49826b36d))
* **statistics:** use generated contracts and preserve matchmaking rank availability ([faa0fe4](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/faa0fe460d4fc73167f7061608c75574e1cc9dd7))

## [1.16.0](https://github.com/ProjectLanternDI3P1P2/player-backend/compare/v1.15.0...v1.16.0) (2026-12-24)


### Added

* **player:** record lobby decisions, hero changes and matchmaking outcomes ([0cf4707](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/0cf47077846ee4dde59f7ba58a34656f06c9ef86))
* **player:** tracer les départs confirmés et la progression individuelle en donjon ([5883255](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/588325560d3d6e8e21f76378468e7eaf3a7b248a))
* **player:** tracer les lobbies clos et l’attente en matchmaking ([1e04ce7](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/1e04ce715af3575baad3a84a12675b5abfd39435))
* record hero creation, confirmed departures and personal dungeon progress ([85b235e](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/85b235e511421ec2bccf414e02b4b35ba8795d76))


### Fixed

* clear the open SonarCloud issues ([e882270](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/e88227084e07e19d5872b88a70f8434e3a8d9593))
* **player:** mask hidden hero names and verify leaderboard source facts ([9fd1a7f](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/9fd1a7fd1575ad028d1cfdf5cda6189bafcb9179))
* **player:** protect hidden hero names and verify ranking sources (lot A) ([6e7b013](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/6e7b01350b61230aa217b5aa422bb711aed6f15d))


### Performance

* **matchmaking:** skip the lobby log arguments when information logs are off ([62a2dcc](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/62a2dccc9405d1f307d2361925ec4ad2a993a4d6))
* **messaging:** skip the consumer log arguments when their level is off ([9884777](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/98847778d98cca0ea32eb9cef43023f1b85e452d))
* **messaging:** skip the publisher log arguments when information logs are off ([c9ced1f](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/c9ced1fd73c365f989922bc22a219016f662f9fb))


### Changed

* **account:** bind the user id header instead of reading the raw request ([7c3e7fa](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/7c3e7fa8062e1906fedd6794751d4299af7720b8))
* **account:** build the Keycloak base address by interpolation ([4e7564c](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/4e7564c43404790dab82f8d987c795efff76dd1b))
* **account:** remove the redundant null-forgiving operators ([395c931](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/395c931a85888729658016875666677a0de68ad6))
* **api:** use the framework constant for the problem details media type ([4a0bc0a](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/4a0bc0ac696ca12ced27fc5d844768db5fdb2bb2))
* **domain:** make DamageCalculator static ([2a0873d](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/2a0873d08442ef4f4e5d2e72fef71a9b83f30591))
* **hero:** suppress CA1862 where EF Core cannot translate the comparison ([4a65772](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/4a657723668cd04c82c96dd22381c6afa8ce8102))
* **hero:** upper-case the searched hero name once, outside the query ([0750963](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/075096312f267648e8dcdb393c215755ad86d97a))
* **lobby:** group the arguments of a lobby command in a record ([e3c76cd](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/e3c76cde0372df97e089f72b01c55b3094f1ecf1))
* **matchmaking:** extract the forming of a group from the planner ([fba1687](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/fba168753231a8768f42d1000b30587285235729))

## [1.15.0](https://github.com/ProjectLanternDI3P1P2/player-backend/compare/v1.14.0...v1.15.0) (2026-12-20)


### Added

* **player:** add the ready state and the hand-over of a lobby ([51a190e](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/51a190ef0bd3449816aa09701dbad95c9d35376a))
* **player:** give a lobby an owner, an invite code and ready members ([3f6bec3](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/3f6bec305a5d19d8bf19e020aec78b2101f458ce))
* **player:** let a member leave a lobby and the owner remove one ([4dc6d56](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/4dc6d56c7ac0ded9f28391c1cfe25ebd364635bf))
* **player:** let a member leave a running dungeon ([f95dec9](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/f95dec93e43833530c49ef9fb4b98b04d0c54d3d))
* **player:** let a player join a lobby with its code ([58f067c](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/58f067c9ff39fe6b8975094aab811e15f48134ea))
* **player:** let the owner start, any member change hero ([0492555](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/04925555f113e6d6cbe79da659d26b7dbc8e37c9))
* **player:** match heroes on their rank in the Leaderboard ([f2afc22](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/f2afc22ea1f33b82375a4a1e62b3cff0cf12b4a1))
* **player:** multiplayer lobbies and rank matchmaking ([8bb8e34](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/8bb8e34dde7aa409ac92e696f5954865c84e7da2))
* **player:** offer lobbies and matchmaking on the hub ([6ea3d23](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/6ea3d2342b672678b213508fc95729b86e14821a))
* **player:** plan matchmaking groups from the players who wait ([a3abf18](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/a3abf18a42872d8a13a6f8700f08c6761617c6a5))
* **player:** share the lobby rules and the lobby events between commands ([b34bbbd](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/b34bbbdc8f8998958744e310864fbef824f4057a))
* **player:** start, cancel and form matchmaking searches ([06d8fa2](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/06d8fa2cdeaf74cba29f4e0e0c5208d41fe88765))
* **player:** store the matchmaking queue ([05c3316](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/05c33162a42586982debd26c43110014836ccbb1))
* **player:** store the owner, the invite code and the ready state ([f37e1e4](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/f37e1e47b8c5aa298c14f100b9e08cc7a4dc6481))


### Fixed

* **matchmaking:** resolve the internal leaderboard service in production ([f64cf9b](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/f64cf9bad05ac17dcf54b18c919167b861c16a51))
* **player:** reconcile multiplayer with current dev contracts and tests ([4a023d1](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/4a023d14180e008d4abd7f55d9ab4fbc40a649e6))

## [1.14.0](https://github.com/ProjectLanternDI3P1P2/player-backend/compare/v1.13.0...v1.14.0) (2026-12-18)


### Added

* **player:** delete account ([d6e0d62](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/d6e0d6209fbdce465db744fd31b2744c1691ee86))

## [1.13.0](https://github.com/ProjectLanternDI3P1P2/player-backend/compare/v1.12.0...v1.13.0) (2026-12-18)


### Added

* **player:** grow hero stats with the level ([0edc991](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/0edc991516981dfd3829fb42af342cb1cf14f007))
* **player:** grow hero stats with the level ([fa6f216](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/fa6f2164cbb1bb56a0cc0e357b214c8c5b37d3c1))


### Fixed

* **player:** create the player on the first profile visit ([c1d89a0](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/c1d89a0c3e73b23ad7baefb48405ccf48753b416))
* **player:** create the player on the first profile visit ([d1ae39c](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/d1ae39c19ff1b5c338322d77d7b74cf322359673))

## [1.12.0](https://github.com/ProjectLanternDI3P1P2/player-backend/compare/v1.11.1...v1.12.0) (2026-12-17)


### Added

* **hero:** let the player choose the gender of a hero ([471e82e](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/471e82e827ce3be360a0e24ef3c362c2c5bdd0bc))
* **hero:** let the player choose the gender of a hero ([acaf2fa](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/acaf2fa07751e96b54b7d8c62c6c6bf73364265f))
* **player:** expose hero IDs and display names for leaderboard profiles ([7e810fc](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/7e810fc043a5cc9fdc33956646a65f957bc61517))
* **player:** expose hero IDs and display names for leaderboard profiles ([c347d85](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/c347d8582757d01fe984b85fcd29d9f9f72cd009))
* **player:** include active public handles in ranking batches ([19f4aa1](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/19f4aa1155cee1dd7757efd6af79a208a129925e))
* **player:** include active public handles in ranking batches ([1b5578c](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/1b5578c712362fa1f352d387258091b8a6237c85))

## [1.11.1](https://github.com/ProjectLanternDI3P1P2/player-backend/compare/v1.11.0...v1.11.1) (2026-12-17)


### Fixed

* **player:** initialize hero attributes by class and backfill zeroed heroes ([87026b2](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/87026b2526860639e5ee2f8ded1fb91aab79b64d))
* **player:** initialize hero attributes by class and backfill zeroed heroes ([9f6d113](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/9f6d113c7863d6cda620eb4c9b73511abf8c54df))

## [1.11.0](https://github.com/ProjectLanternDI3P1P2/player-backend/compare/v1.10.0...v1.11.0) (2026-12-16)


### Added

* **player:** verify hero ownership and run participation for Reward ([c3c47f0](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/c3c47f0af8904005e9f2fb88d9d46ac99f2ddd94))
* **player:** verify hero ownership and run participation for Reward ([585f12e](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/585f12e83b08a26d26c8fa04f6911ec1893d7891))

## [1.10.0](https://github.com/ProjectLanternDI3P1P2/player-backend/compare/v1.9.0...v1.10.0) (2026-12-16)


### Added

* **player:** abandon and resume game ([5d26a36](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/5d26a361b84acd0c1e201d5643d272a593cd19c8))
* **player:** abandon and resume game ([63f3a21](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/63f3a2152f6ae684e86d523b443e604c383e2f14))
* **session:** enforce session state machine and expose lifecycle timestamps ([1ae4808](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/1ae48083f3bf561a9d1293e8235964d2686cd647))


### Fixed

* **player:** consume Dungeon.Contracts 11 and prepare Player.Contracts 8 ([5a915b1](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/5a915b167bc49ea2eea69c9a8a93188263946b8e))
* **player:** send the authenticated requester and session creator to Dungeon ([1919501](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/19195017df449eb43c05c5baee35ffa666ee863b))
* **player:** send the authenticated requester and session creator to Dungeon ([f844985](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/f844985a88eba516ed4602bb770115a376fcc515))
* **player:** use generated run start identities from Dungeon.Contracts 10 ([6bccace](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/6bccace683b64105a11d9ced2c39bc75bf20f231))
* **player:** use generated run start identities from Dungeon.Contracts 10 ([dc64db1](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/dc64db10d1ed8af2a94774729ee2992574233c96))
* **player:** use the gateway user id as the id of new players ([b263a47](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/b263a479062a3d501e00e79751880a608a764aec))
* **player:** use the gateway user id as the id of new players ([a8944ab](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/a8944ab4101b3f0f6bd7c0c1418fcff7e818c767))
* **player:** version contrat ([e91b9a6](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/e91b9a62997b517490680d72a2867dc94a6b7a51))
* **player:** version contrat ([776fd80](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/776fd8046b86fd6e31dcfbea7f97bf5075cdafc1))
* **session:** close a lost run as Defeated instead of Failed ([deb9f56](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/deb9f5622f18ebca6a20177f333cf1917582f6aa))
* **session:** make the lifecycle migration replayable and rolling-deploy safe ([7650765](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/76507659dfbcd1bc4f10f1541cf8857aff4663f1))
* **session:** migrate existing defeats and drop the created_at default ([e630fae](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/e630fae1deabdddacb1a8b2a2c79ccad9cbee680))


### Changed

* **session:** make Close the only way to end a session and drop the unused repair ([7c96867](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/7c968679ee5896f2f03e09ff122d135735ee8c92))
* **session:** record unchanged-status facts only on the current status ([40212bb](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/40212bbbb3f0798a6306bf1fe3b4432715b7b1e5))

## [1.9.0](https://github.com/ProjectLanternDI3P1P2/player-backend/compare/v1.8.0...v1.9.0) (2026-12-15)


### Added

* **hero:** expose internal ranking profiles ([8ca4ca3](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/8ca4ca3a7434869974583ece9400915db42faee0))
* **player:** track dungeon progression per hero and replicate combat levels ([35aecb9](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/35aecb99a60b2aade788589e098305aeacbfb9f5))
* **player:** track personal dungeon progression and apply hero level changes ([55805f7](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/55805f7ae71852dfc67a7fa14fb0c1a0fb1f931f))

## [1.8.0](https://github.com/ProjectLanternDI3P1P2/player-backend/compare/v1.7.0...v1.8.0) (2026-12-15)


### Added

* **signalr:** distribute hub messages through Redis ([ad1b4f4](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/ad1b4f4e9d860f7c42e201af3fbd595ff6eedcfc))
* **signalr:** distribute hub messages through Redis ([d1dae21](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/d1dae21d0a9869c307b36a0bc96e2f543dbca181))

## [1.7.0](https://github.com/ProjectLanternDI3P1P2/player-backend/compare/v1.6.2...v1.7.0) (2026-12-15)


### Added

* **player:** add anonymous cacheable public profile endpoint ([6149f89](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/6149f895c7dd82fb03aae532f51fd074b21cb967))
* **player:** close the game session when its dungeon run ends ([09e4375](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/09e437525604cdd6f9dcad7d2a8e56bdde9cd60a))
* **player:** close the game session when its dungeon run ends ([023a32f](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/023a32f299d40771b234eff43bfb033a6bc3028b))
* **player:** publish persisted lobby joins for collection ([7c20029](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/7c200297a167612cf51f34d426211ae7b26b00b4))
* **player:** publish persisted lobby joins for collection ([e1ce84d](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/e1ce84dcb5fabd4a3b4ac58c9de8a37080ef381e))
* **player:** send participant owners when starting dungeon runs ([4ca80af](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/4ca80af58064e35c6ddd31010429ad0ed9d8069e))
* **player:** send participant owners when starting dungeon runs ([4ea10e8](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/4ea10e84f1cda3de5c69025b61680e8089f9ded4))


### Fixed

* **player:** target Dungeon contracts 8 for participant owners ([ce326cf](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/ce326cf72e8a5534e7618d778b85759836a11230))

## [1.6.2](https://github.com/ProjectLanternDI3P1P2/player-backend/compare/v1.6.1...v1.6.2) (2026-11-27)


### Fixed

* **cd:** sign the image before pushing it to Harbor ([fd1de87](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/fd1de8714ee2b0c6e5ef891af054534e23a11692))

## [1.6.1](https://github.com/ProjectLanternDI3P1P2/player-backend/compare/v1.6.0...v1.6.1) (2026-11-27)


### Fixed

* **docker:** force build platform to linux/amd64 ([071f033](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/071f0338055a296d7816e5cbba5478fd540f7c8d))
* **docker:** force build platform to linux/amd64 ([31c022e](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/31c022eb9af059e97206db5a035b1e00e32a330b))
* **player:** set hero combat defense to 0 ([070fb94](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/070fb945c3d597b546ac024bf9eb857bc9622b8d))

## [1.6.0](https://github.com/ProjectLanternDI3P1P2/player-backend/compare/v1.5.0...v1.6.0) (2026-11-26)


### Added

* **logging:** emit structured container logs ([be89aa4](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/be89aa457998351531f573797fb1b2c59f2a1d70))
* **logging:** emit structured JSON container logs ([ef9fae3](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/ef9fae3a64c4ab7b3b480cd5660485c5be0489e6))
* **session:** guarantee a single active session per hero ([f251943](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/f251943439038b78725ffbf82db85ed96c699c1c))

## [1.5.0](https://github.com/ProjectLanternDI3P1P2/player-backend/compare/v1.4.0...v1.5.0) (2026-11-25)


### Added

* **hero:** expose the hero appearance over gRPC ([c79069d](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/c79069dc27f183248181dfcdc49a2309920019a6))
* **hero:** expose the hero appearance over gRPC ([65ff129](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/65ff1290ff475153f77ac650abf705760bc632d0))

## [1.4.0](https://github.com/ProjectLanternDI3P1P2/player-backend/compare/v1.3.0...v1.4.0) (2026-10-23)


### Added

* **auth:** authorize player hub commands ([13a6cdf](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/13a6cdf4ebe25897e8bff6ff4af038e0c315bdff))
* **auth:** link players to external identities ([e3ca636](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/e3ca63627090ed37b1b92699bc86d270ffbd15c3))
* **auth:** resolve players from gateway identity ([19e7a15](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/19e7a15ee6f8af8fc1ee049fc1ecc69c02bd4045))
* **migrations:** add migration-only command for GitOps jobs ([7f1d0f0](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/7f1d0f02b473f8ca79debdf2a6aa8c51f2441ef2))
* **migrations:** add migration-only image command for GitOps ([dc28416](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/dc28416ca8d65389f798881a1939ecdd5af08185))
* **player:** delete a hero (US-PLAYER-10) ([036806e](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/036806e90b9a41386167dbc7d422b63d31ab651a))
* **player:** delete a hero (US-PLAYER-10) ([fe9a01d](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/fe9a01d64f7055fd7b107841c927175502ccb750))
* **player:** namespace HTTP routes by service ([1207235](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/12072353125311ca6d4020f3c564f9aa899b3d33))
* **player:** namespace HTTP routes by service ([186e05d](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/186e05d99ee13ec4040382a5c22192417005ff54))
* **player:** reset development database ([b57b7a6](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/b57b7a6eedf4aed61cbe752d2aefe251271bd545))
* **player:** reset development database ([d68a010](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/d68a01004e2cb99702aabe95147f016ea37115c8))
* **player:** seed a stable demo roster ([b6c1fb0](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/b6c1fb065867eebbef8842152325b1c17b93e636))
* **player:** seed a stable demo roster ([bbab886](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/bbab8862b1b3b7cfa0ca98835142ee7a21c4076a))
* **player:** store the appearance chosen at hero creation ([e550c0d](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/e550c0d7207d2bc459ef8b5865088cc62ef65698))
* separate package and local Docker builds ([34310f7](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/34310f7f78bb95c83a3aa37fd4cec7fe5fcbd173))
* separate package and local Docker builds ([11db173](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/11db1734d05dba523c6dbbfa6de5a7b387a3b859))
* **session:** start dungeon runs with replay seeds ([946d650](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/946d6509a2193088ac56008ee5b7e428fbad8324))
* **session:** start dungeon runs with replay seeds ([ff5248f](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/ff5248f2e90e98a26444a46bd3b2704b005adcc5))


### Fixed

* align dungeon client coverage with contract ([31d3040](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/31d3040ecc6b405e147ad6a0aabd881f5202552d))
* **auth:** keep legacy clients authenticated ([5362544](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/53625444333521b9094f6b9c611bec13dda92659))
* **cd:** publish images through groupe7 Harbor domain ([a97e1ca](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/a97e1ca24813c21d44b657a8617b43b256f0b2e0))
* **cd:** publish through Harbor 192.214.203.200:18443 ([fad90b5](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/fad90b58315e1567bf95f2644fb37b5c520687a5))
* **cd:** publish through private Harbor 10.4.111.200:18443 ([9d74232](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/9d74232207e621d4f545d45081df95b12eb7a386))
* **cd:** publish through private Harbor endpoint ([28b0639](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/28b06392c422d6c18035055863ad5cee397102bb))
* **cd:** use shared workflow with new Harbor endpoint ([d65af74](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/d65af742df43764dc7c87f361b51caed1511d4f4))
* ci ([d4b936b](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/d4b936b2e37e552aaa8c7ae6f0c7ce6e57b28897))
* **ci:** authenticate GitHub Packages restores ([f1b7ef5](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/f1b7ef5b8bb02aca5d73b4c9b20778af1fbe966f))
* **ci:** pin reusable workflow revision ([88a3e98](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/88a3e98900f59a1ab4d89d29675201c8d6722198))
* **player:** lock the hero before its sessions when deleting it ([1f88234](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/1f8823489f880ddeb13ccc5c129e30853225bf53))
* **player:** merge hero appearance with session changes ([5f96911](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/5f969118ab4ad17e16e5c7af7af303d0f15ecefd))
* update contract version ([b278f00](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/b278f0097ecebf2170f632be656f17b0fca4ad26))


### Changed

* **player:** expose the hero's open session as one activeSession object ([c593730](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/c593730592d995fb0544237c34d62317104ddb45))
* **session:** model lifecycle states as enums ([407e314](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/407e314047ff2765ec294ce1b48863abf46a1f9b))

## [1.3.0](https://github.com/ProjectLanternDI3P1P2/player-backend/compare/v1.2.0...v1.3.0) (2026-10-01)


### Added

* add realtime solo lobby lifecycle ([bff1c84](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/bff1c84257519e1bf7110dd03cf9c615eb20069c))
* allow changing a lobby hero ([4f07f4f](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/4f07f4fd8aeed1b0a322a54c1fc83a6d689a034e))
* configure CORS origins through options ([a9b5524](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/a9b55249f41595e2de4f342d8376b059ac4b4974))
* create game sessions through PlayerHub ([1f2787e](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/1f2787ef73a0ac4b0af730487ebf62cc7f031ecc))


### Fixed

* format ([2471a37](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/2471a37fe576cf3d1d0d567393abb6241d6b1056))
* format and tests ([844f48b](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/844f48b711e98d95ce5a4b0c06929b77d34164b2))
* publish a single changed lobby hero ([4bde892](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/4bde892aff8d86b4777c338c876fb70c4ad47c10))
* use generic SignalR filter registration ([23ed645](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/23ed645cf92c1a0d1148b1308628a0059b90201a))


### Changed

* centralize SignalR command errors ([edb537c](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/edb537c4aafdbe69f24fb41a9013b1789327188b))
* share game session idempotency handling ([00cba9c](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/00cba9c27127310d28f7d742a67dca2efc7628eb))
* share lobby command preparation ([3b70bd2](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/3b70bd27da86044c1e5c081cbb3add1dcd08b181))

## [1.2.0](https://github.com/ProjectLanternDI3P1P2/player-backend/compare/v1.1.0...v1.2.0) (2026-09-30)


### Added

* **database:** migrate and seed development data ([64a6992](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/64a6992c07c1f7510c39810263a12a688d304c7b))
* **database:** migrate and seed development data ([7c77c8b](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/7c77c8bec35cb6dba37568f0c3ba38297bcc6314))
* **grpc:** propagate correlation IDs ([ff71dde](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/ff71ddebda9e7b6db5b0e72a3142e56a216987cd))
* **grpc:** propagate correlation IDs ([d31b1af](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/d31b1af279eff3836148f0ed3f54882094b045b3))
* **hero:** add hero creation endpoint ([95b6af3](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/95b6af31c5ce904cfb713c504dd5f7c9d5a6baad))
* **hero:** add hero sheet endpoint ([07b8027](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/07b802745657d1ab5e41590cdf20392c014e3924))
* **hero:** expose class descriptions ([83a199d](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/83a199d0c870ba6a4b884431c3205332367bdb24))
* **hero:** expose creation date in hero summaries ([65caf7a](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/65caf7a288f9e15c736da58e795e4f2fd631320f))
* **hero:** expose creation date in hero summaries ([9e81fd8](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/9e81fd8c3797902550af8aa0a5be19fca24398fc))
* **hero:** list player heroes ([d1481ad](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/d1481ad14419ebfb7b079c824c6a8d00f47878a1))
* **hero:** persist selected hero ([1844d96](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/1844d96ba5740a1bb5dd5ada58b245d0346aad06))
* **openapi:** persist user ID in Scalar ([9ec7b32](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/9ec7b3256facc8f14894a1c4f32cef252c3a78f8))
* **openapi:** persist user ID in Scalar ([f837244](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/f837244c80f77f5e8b929a72fe761a834094fc0c))
* **player:** add hero deselection endpoint ([43b2f8d](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/43b2f8d9e6cc8651b3a5821b7d1e1168af167f68))
* **player:** add hero deselection endpoint ([831021a](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/831021a3f6c2e49fdfb13923c2058452b6eb2fb7))
* **player:** implement player data model persistence ([94062d8](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/94062d8b3558a5245c361ffe3b46407582f9662b))
* **player:** implement player data model persistence ([89244c7](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/89244c7cf6764fae54f99eca78a05e0be9991788))
* **session:** start solo dungeon runs ([de16d5a](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/de16d5abfdd6764daffc86484f1ad21d14bcbfb7))
* **template:** complete database and integration examples ([a3ed989](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/a3ed989b90febd9633a06bcddb733393524ba06d))


### Fixed

* **ci:** harden Docker publishing workflow ([d30f774](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/d30f7749bd2ebda2a199d3390b76fa89e52e075f))
* **ci:** provision PostgreSQL for Sonar tests ([125c52a](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/125c52ae5fd0a7e76ff4ada9089b6a19d3ab1b50))
* **database:** add Player initial migration ([3aae4fc](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/3aae4fc2f1afd5c0a76baa653c1ecc1d9d8dcb85))
* **database:** align migration workflow documentation ([1377c11](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/1377c112b8c1e3078eac0966d118789c404c5bb1))
* **database:** retain migration workflow ([791644c](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/791644c7e7669605c7c753b87d1816502d6568e5))
* **docker:** include dockerignore in application project ([fdedfc4](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/fdedfc42df92463c9fed47d76c222c3f11911dde))
* **docker:** include dockerignore in application project ([6014816](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/60148164bcc39252c68ae46fc06e1f96d68d9e84))
* **hero:** complete list summary merge ([930ed1f](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/930ed1f5cdee55a2e1bb39b78a6f754877e73ded))
* **hero:** isolate class listing integration test ([08c8c52](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/08c8c527969a9199aea7bcd813712f775da55a31))

## [1.1.0](https://github.com/ProjectLanternDI3P1P2/player-backend/compare/v1.0.0...v1.1.0) (2026-09-23)


### Added

* add ef core migration tooling ([b3abca4](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/b3abca46187ee86de0eda40e2da4ef26ef68e275))
* add ef core migration tooling ([e62b3f1](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/e62b3f12e77dce1622db927db6ad55cceaf05166))
* enforce command transaction boundary ([4096387](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/40963875235dde96cbfbe0d22352baf86f1d5255))
* publish player created events through RabbitMQ ([40727b6](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/40727b6125a422e1cbbeefaab2d17520c4ce2650))
* publish player created events through RabbitMQ ([cccf22e](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/cccf22eebfad251aee42150c4ba83fea8879c20c))

## [1.0.0](https://github.com/ProjectLanternDI3P1P2/player-backend/compare/v0.1.1...v1.0.0) (2026-09-22)


### ⚠ BREAKING CHANGES

* **contracts:** release protobuf contracts independently

### Added

* **contracts:** publish protobuf package ([5df7049](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/5df7049dcb876f7f821bc58759f0fef43d7e6ec6))
* **contracts:** release protobuf contracts independently ([d7cefcb](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/d7cefcb8b517075887b9f33c90c4262bac64a212))
* **grpc:** add infrastructure player client ([00a2531](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/00a2531a16d93773e7bed45485eefc608314030a))
* **grpc:** expose player service internally ([b374c80](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/b374c80622924deaa333dabc33f350175f8b1e88))
* Mise en place d'un exemple de service GRPC client et serveur ([550c759](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/550c759e0f5de9d7d8cebb07b2f489016918cb07))

## [0.1.1](https://github.com/ProjectLanternDI3P1P2/player-backend/compare/v0.1.0...v0.1.1) (2026-09-05)


### Fixed

* run the container as the unprivileged app user ([#8](https://github.com/ProjectLanternDI3P1P2/player-backend/issues/8)) ([894be3f](https://github.com/ProjectLanternDI3P1P2/player-backend/commit/894be3fe28e64218726b2dbc2e2bccb7efb9846b))
