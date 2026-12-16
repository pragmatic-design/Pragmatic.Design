# Changelog

All notable changes to Pragmatic.Design are documented in this file.

This project follows [Semantic Versioning](https://semver.org/spec/v2.0.0.html) and
[Conventional Commits](https://www.conventionalcommits.org/).

Pre-release versions (`-alpha.N`) may introduce breaking changes between versions.
Stable releases (`1.0.0` and later) follow strict semver.

## [1.0.0-alpha.7] - 2026-12-16

### Features

- **identity**: Provision the local user on the first sign-in (#1197)
- **persistence**: Upsert by logic key through IBulkRepository (#1196)
- **persistence**: Opt into snake_case names per solution (#1191)
- **imaging**: Write webp lossy and smaller png through encode (#1195) [**breaking**]
- **persistence**: Let a relation refer to the target's logic key (#1192)
- **testing**: Contract the 401 of an endpoint needing only sign-in (#1190)
- **persistence**: Read, sort and filter by an option's label (#1179)
- **persistence**: Choose a key from a list each tenant edits (#1177)
- **persistence**: Refuse a retired lookup row where a write chooses it (#1162)
- **persistence**: Store and send an enum option set by its key (#1155)
- **persistence**: Translate smaller query shapes on sql (#1154)
- **persistence**: Run joins, groups and set operations at sql runtime (#1152)
- **persistence**: Translate invoked lambdas and root subqueries on sql (#1151)
- **persistence**: Run a select seen by the generator on the sql runtime (#1150)
- **persistence**: Read a json key known only at runtime on sql (#1148)
- **imaging**: Draw the exact area where a path overlaps itself (#1133)
- **imaging**: Find a printer profile's black point through its b2a0 (#1132)
- **imaging**: Write exif, xmp and iptc into a tiff (#1130)
- **benchmarks**: Measure peak memory in the imaging comparison (#1126)
- **imaging**: Read and write the avif container in managed code (#1123)
- **imaging**: Keep full chroma in a jpeg from quality 85 up (#1116)
- **imaging**: Qr numeric and alphanumeric modes, every ecc level (#1113)
- **imaging**: Draw svg text, gaussian blur and embedded images (#1112)
- **imaging**: Draw svg gradients, clip paths and masks (#1111)
- **imaging**: Draw svg files, the static subset (#1109)
- **imaging**: Read and write the frames of animated webp and apng (#1108)
- **imaging**: Read, resize and write every frame of an animated gif (#1107)
- **imaging**: Read and write ico, tga, netpbm and qoi (#1106)
- **imaging**: Time drawing against skiasharp, no allocation per draw (#1105)
- **imaging**: Draw text and text watermarks, noto sans by default (#1104)
- **imaging**: Read the outlines of cff fonts (#1103)
- **imaging**: Move the font parsers into the core, read glyph outlines (#1102)
- **imaging**: Clip drawing to a path, nested (#1101)
- **imaging**: Paint shapes with gradients, patterns and blend modes (#1100)
- **imaging**: Stroke vector paths with joins, caps and dashes (#1099)
- **imaging**: Fill vector paths by their exact area (#1097)
- **imaging**: Convert cmyk and ycck jpeg through their cmyk profile (#1096)
- **imaging**: Decode cmyk, ycck, 12-bit and arithmetic-coded jpeg (#1094)
- **imaging**: Load a thumbnail with the jpeg reduced on decode (#1082)
- **imaging**: Smart crop by attention and by entropy (#1079)
- **imaging**: Blurhash and thumbhash placeholders (#1078)
- **imaging**: Histogram, dominant colours and perceptual hashes (#1077)
- **imaging**: Indexed png output (#1076)
- **imaging**: Composite, mask and watermark (#1074)
- **imaging**: Convolution, median, sobel and an unsharp amount (#1073)
- **imaging**: Rotate by any angle, warp, pad and trim (#1072)
- **imaging**: Gamma, levels, curves and threshold (#1071)
- **imaging**: Saturate, hue rotate, sepia, invert and tint (#1070)
- **imaging**: Write the exif and xmp of a webp (#1067)
- **imaging**: Edit the iptc of a jpeg or png (#1066)
- **imaging**: Read the iptc of a jpeg, png or tiff (#1064)
- **imaging**: Edit the xmp of a jpeg or png, and remove its gps (#1063)
- **imaging**: Read the xmp of a jpeg, png, webp or tiff (#1061)
- **imaging**: Edit exif, remove gps and strip to a kept set (#1060)
- **imaging**: Read the exif of a jpeg, png, webp or tiff (#1059)
- **imaging**: Convert colour profiles with the rendering intent asked (#1058)
- **imaging**: Convert a lut-based rgb colour profile to srgb on load (#1057)
- **imaging**: Convert a grey colour profile to srgb on load (#1055)
- **imaging**: Keep an embedded colour profile on request (#1054)
- **imaging**: Convert an embedded rgb colour profile to srgb on load (#1052)
- **imaging**: Keep a file's pixel depth through the pipeline (#1035)
- **imaging**: Decode and encode tiff managed (#1034)
- **imaging**: Decode and encode gif managed (#1033)
- **imaging**: Decode and encode bmp managed (#1032)
- **imaging**: Encode webp lossy managed, as an explicit opt-in (#1025)
- **imaging**: Encode webp lossless managed (#1022)
- **imaging**: Decode webp managed (#1020)
- **imaging**: Run png, jpeg and every operation on the managed core (#1010)
- **imaging**: Import the managed codec core from the spike (#1007)
- **persistence**: Compile maxbyasync and minbyasync on documents (#979)
- **persistence**: Compile the outer joins on the documents engine (#976)
- **persistence**: Compile maxbyasync and minbyasync on the sql engine (#974)
- **persistence**: Compile right and full outer joins on the sql engine (#973)
- **persistence**: Read a devexpress grid through the repository (#956)
- **persistence**: Run a grid filter search on every engine (#955)
- **persistence**: Read cacheable queries through the cache on engines (#953)
- **persistence**: The lookup cache on every engine (#952)
- **persistence**: One commit observer on every engine (#948)

### Bug Fixes

- **identity**: Keep the display-name claim apart and expose the email (#1189)
- **persistence**: Report an [Entity] without IEntity at the attribute (#1187)
- **composition**: Report each database in /health, print logs once (#1186)
- **persistence**: Write every mapped column in a generated bulk write (#1185)
- **persistence**: Name an entity's table in one place for ef core (#1184)
- **composition**: Make maintenance mode safe by default (#1183)
- **benchmarks**: Stop judging ef core's cache, bound the adapter row (#1156)
- **deps**: Pin microsoft.bcl.cryptography to the patched 10.0.16 (#1158)
- **imaging**: Decode a jpeg the adobe marker says is rgb as rgb (#1131)
- **imaging**: Keep a jpeg's afcp trailer offsets right after an edit (#1129)
- **imaging**: Halve an odd side symmetrically and resize on the source (#1092)
- **imaging**: Refuse a jpeg with a frame header and no scan (#1090)
- **imaging**: Read icc colorants without temporary arrays (#1056)
- **imaging**: Blur and sharpen translucent images premultiplied (#1037)
- **benchmarks**: Allow another thread's bytes on the slow imaging rows (#1017)
- **benchmarks**: Measure on a benchmarkdotnet that recognises net10 (#1013)
- **agent**: Start the test daemons from a defined environment (#978)
- **agent**: Stop the daemons a failed start leaves running in a test (#975)
- **gate**: Clear what an earlier run left running, on windows too (#966)
- **agent**: Report the gossip port an agent bound with --port 0 (#961)
- **endpoints**: Answer a body missing required members with 422 (#958)
- **showcase**: Count a grid search's matches and page it once (#950)
- **persistence**: Keep the outcome out of a paged response body (#944)
- **persistence**: Order a paged query by its key when no sort applies (#943)
- **documents**: Refuse an encrypted part in a docx template (#942)
- **scripts**: Keep why a test failed when its suite runs on two targets (#941)

### Performance

- **imaging**: Convert 8-bit pixels to srgb in vector lanes (#1128)
- **imaging**: Encode a png into one array of its size (#1125)
- **imaging**: Shuffle whole-byte 32-bit bmp bitfields four at a time (#1124)
- **imaging**: Cost webp bits with libwebp's entropy table (#1122)
- **imaging**: Compile the hot decode paths once, not three times (#1117)
- **imaging**: Take the blur kernel from the stack, not the heap (#1114)
- **imaging**: Write a jpeg thumbnail from its rows into a jpeg (#1089)
- **imaging**: Hold the symbols a jpeg encode produces, not the most (#1088)
- **imaging**: Decode a baseline jpeg into a ring of three mcu rows (#1084)
- **imaging**: Make a jpeg thumbnail from rows, not a decoded image (#1083)
- **imaging**: Measure the peak memory of concurrent uploads (#1081)
- **imaging**: Keep the webp decoders' state on the thread (#1031)
- **imaging**: Inline the webp 4 x 4 reconstruction (#1030)

### Documentation

- **security**: Release a patch for ghsa-jhxf-6qff-p2jg in alpha.7
- **readme**: Add an acknowledgements section (#1198)
- **skills**: Follow the release, fix six errors, add a licence table (#1188)
- **imaging**: A feature matrix generated from tests (#1127)
- **imaging**: Point the metadata still to come at its issues (#1069)
- **imaging**: Name each library's licence in the comparison report (#1051)
- **imaging**: Record the first comparison with other libraries (#1047)
- Say an application on the sql engine is a native aot application (#981)
- **persistence**: State the decided ef core only features and a gap (#964)
- **skills**: Answer six questions an agent had to guess (#945)
- Move the skills and the guides to 1.0.0-alpha.6 (#934)

### Testing

- **imaging**: Hold an oriented jpeg thumbnail to the load's (#1087)
- **persistence**: Hold open the race a refused mongod start can lose (#1080)
- **imaging**: Compare the imaging core with other .NET libraries (#1046)
- **imaging**: Record the pixel buffer's growth in the baseline (#1036)
- Compare images and pdf pages visually against references (#1019)
- **aot**: Publish the composed host on the documents engine (#982)
- **invoicing**: Count only the observed host's response writers (#960)
- **persistence**: Change a cosmos container on an emulator of its own (#954)

### CI/CD

- **benchmarks**: Run the head alone on a pull request (#1193)
- **benchmarks**: Measure a failing row again before the ratchet fails (#1160)
- Run the hermetic suites in three jobs beside the build (#1110)
- **benchmarks**: Run a pull request's benchmarks with fewer iterations (#1091)

### Chores

- **site**: Drop the ignore entry for a withdrawn advisory (#967)

## [1.0.0-alpha.6] - 2026-11-21

### Bug Fixes

- **tests**: Give the compile harness the extensions .NET 11 moved (#936)

### Documentation

- Move the skills and the guides to 1.0.0-alpha.5, net11.0 first (#930)

### Build System

- Ship every runtime package on net10.0 and net11.0 (#933)

## [1.0.0-alpha.5] - 2026-11-21

### Features

- **jobs**: A durable job store on the sql and documents engines (#922)
- **persistence**: Refuse a second open stretch on the documents engine (#918)
- **persistence**: Read a temporal relation at an instant on engines (#916)
- **persistence**: Read a [GenerateTimeline] timeline on every engine (#914)
- **persistence**: Register a trait child's repository on ef core (#912)
- **persistence**: Read a row with its navigations through EF Core too (#911)
- **messaging**: Read a saga's status through its repository (#908)
- **serialization**: Describe a c# 15 union by its cases in json (#897)
- **endpoints**: Document each case of a union error type (#896)
- **result**: Give a c# 15 union error set its IError (#892)
- **generator**: Read typed json metadata wherever the consumer can (#864)
- **runtime**: Ship Templates and Configuration for net11.0 as well (#862)
- **generator**: Emit for what the consumer's compilation can express (#843)

### Bug Fixes

- **scripts**: Find a release note in backticks and in the root readme (#929)
- **persistence**: Send a long text whole through a kept sql command (#921)
- **testing**: Start a transition contract where the create leaves it (#919)
- **messaging**: Leave ended sagas out of the in-memory active reads (#910)
- **audit**: Report an [Audited] engine boundary with no trail to write (#903)
- **persistence**: Snapshot a localized field by its text on documents (#886)
- **messaging**: Keep the bus's dynamic fallback out of native aot (#872)
- **host**: Map the invoke dispatcher on a host without endpoints (#871)
- **events**: Keep the dynamic fallback out of native aot builds (#870)
- **host**: Register ef core tracing only where ef core is (#868)
- **host**: Read telemetry and register enums without reflection (#861)
- **persistence**: Refuse a null sort or column in a grid request (#856)
- **host**: End the process when a worker fails after startup (#848)
- **documents**: Read a stored double as the decimal it spells (#846)
- **openapi**: Ship the transformers for ASP.NET Core 11 as well (#844)
- **site**: Give the home page header a solid background (#828)

### Documentation

- Say what .net 11 support means and how to start on it (#928)
- **persistence**: Generate the page of what the engines cover (#879)
- **result**: Study a c# 15 union or closed hierarchy as the error type (#867)
- Say what the packages support on .NET 11 (#840)
- **roadmap**: Say what the beta waits for (#822)
- **skills**: Point the skills at the 1.0.0-alpha.4 packages (#827)

### Testing

- **result**: Read a storing benchmark's arrays into locals first (#913)
- **showcase**: Run authorization, query, validation tests on engines (#907)
- **showcase**: Run the domain action tests on the engines (#906)
- **showcase**: Record the jobs tests as the engines' job store gap (#905)
- **showcase**: Measure the entity persistence tests on the engines (#902)
- **showcase**: Run the endpoint tests on both engines (#891)
- **showcase**: Run the cross-cutting tests on both engines (#885)
- **aot**: Publish one composed host on the Sql engine Native AOT (#860)
- Fail the gate on generated code that c# 15 reads differently (#833)

### Build System

- Remove the generator-runtime dual target, which never applied (#849)
- Validate one public api across a package's target frameworks (#842)
- **migrations**: Build the migrate cli without static web assets (#829)

### CI/CD

- **examples**: Run the invoicing application on net11.0 (#926)
- Build the sql server full-text image once per dockerfile (#895)
- Build the sql server full-text image without the ubuntu archive (#894)
- Run the native aot smokes on every full change and every release (#880)
- Run the gate on the .NET 11 sdk beside the pinned one (#830)

## [1.0.0-alpha.4] - 2026-11-16

### Features

- **audit**: Record the operation an entry's operation was nested in (#809)
- **persistence**: Let a grouped view answer the empty enum values (#808)
- **persistence**: Reload a lookup on every host the cache reaches (#807)
- **testing**: Add a factory that builds a worker host for tests (#806)
- **multitenancy**: Generate the tenant store over a [TenantSource] (#799)
- **persistence**: Apply a relation's OnSoftDelete on documents (#797)
- **persistence**: Apply a relation's OnSoftDelete on the sql engine (#796)
- **featureflags**: A tenant flag context and a gate on operations (#794)
- **client**: Sse endpoints in the typescript client (#793)
- **notifications**: Webhook secrets per destination, retries and ids (#792)
- **notifications**: A configurable webhook timeout (#791)
- **notifications**: An e-mail sender per tenant (#790)
- **actions**: Bind the request's tenant into an operation (#789)
- **actions**: An invariant declares its code, member and parameters (#788)
- **persistence**: Place the null keys of a sort (#787)
- **persistence**: Lift only the soft-delete filter on an operation (#786)
- **actions**: Include navigations on a list load (#785)
- **persistence**: A filtered unique index on ef core (#784)
- **persistence**: An error code on a unique index (#783)
- **authorization**: Manage groups and give their roles to members (#781)
- **authorization**: Revoke a role's permissions, deactivate a role (#779)
- **multitenancy**: Refuse a tenant on a platform operation (#776)
- **authorization**: Grant permissions to an anonymous caller (#775)
- **result**: Add money arithmetic that answers a currency mismatch (#755)
- **persistence**: Let a relation say what a soft delete does (#754)
- **jobs**: Let a host schedule jobs without running them (#684)
- **showcase**: Resolve the signed-in user on the engine hosts (#605)
- **persistence**: Make a documents user's read repository its lookup (#604)
- **persistence**: Make a sql engine user's read repository its lookup (#603)
- **identity**: Read the user resolver through an IUserLookup (#602)
- **i18n**: Resolve the config providers asynchronously on a request (#601)
- **showcase**: Start the showcase host on each engine (#561)
- **showcase**: Build the module projects on each engine in the gate (#550)
- **persistence**: Keep an entity hierarchy on the documents engine (#545)
- **messaging**: Keep sagas on the sql and documents engines (#531)
- **notifications**: Keep the notification records on the engines (#530)
- **authorization**: Declare the management package's indexes (#527)
- **persistence**: Declare a non-unique index that every engine reads (#525)
- **persistence**: Check temporal relation constraints on the engines (#521)
- **persistence**: Run a specification's derived query on the engines (#520)
- **persistence**: Run a declared query with a key join on the engines (#519)
- **persistence**: Group a declared query's view on the engines (#518)
- **persistence**: Read a projectable member in a declared projection (#517)
- **persistence**: Run a query that maps in memory on the engines (#515)
- **persistence**: Join a one-to-one from its principal side on sql (#510)
- **persistence**: Read another module's entities on the engines (#509)
- **persistence**: Match text ignoring case on the engines (#498)
- **persistence**: Compile a complex filter on the documents engine (#494)
- **persistence**: Read a navigation's field in a documents projection (#492)
- **authorization**: Run the rbac management package on every engine (#491)
- **persistence**: Compile a complex filter and a lookup tree on sql (#489)
- **persistence**: Store times of day and read mapped paths on documents (#485)
- **persistence**: Store a localized string on the persistence engines (#484)
- **persistence**: Refuse a relation between entities on two engines (#465)
- **cryptography**: Keep the subjects' keys on the sql and docs engines (#461)
- **persistence**: Store a protectedvalue field on the documents engine (#460)
- **cryptography**: Store a protectedvalue column on the sql engine (#458)
- **persistence**: Generate the local identity store on every engine (#440)
- **persistence**: Store owned types as nested documents (#439)
- **persistence**: Own an identity record on the sql engine (#438)
- **persistence**: Describe owned types in the sql engine's schema (#437)
- **privacy**: Run the subject registry on the sql and documents engines (#433)
- **audit**: Run the audit trail on the sql and documents engines (#428)
- **messaging**: Run the outbox on the sql and documents engines (#415)
- **events**: Run the event outbox on the sql and documents engines (#410)
- **persistence**: Run the bulk writes on the documents engine (#405)
- **persistence**: Run the bulk writes on the Sql engine (#404)
- **persistence**: Declare the bulk writes as a neutral contract (#403)
- **persistence**: Link rows by key on the Sql engine (#402)
- **persistence**: Load a handed-over entity's graph on the Sql engine (#401)
- **privacy**: Generate access and erasure adapters on the engines (#400)
- **persistence**: Generate cascade handlers on the engines (#399)
- **persistence**: Generate attachments and their purge on the engines (#398)
- **persistence**: Generate tags and their actions on the engines (#397)
- **persistence**: Generate the note actions and list on the engines (#396)
- **persistence**: Generate the comment actions and list on the engines (#395)
- **persistence**: Filter pending and internal comments on the engines (#394)
- **persistence**: Generate comment and note children on the engines (#393)
- **persistence**: Save a mutation's children on the sql engine (#392)
- **persistence**: Load a mutation's navigations on the sql engine (#391)
- **persistence**: Compile a load with includes on the sql engine (#390)
- **persistence**: Run a declared query on the sql and documents engines (#389)
- **persistence**: Read a stale save as a concurrency error on ef core (#385)
- **persistence**: One row version member on every engine (#384)
- **persistence**: Describe a logic key in the sql engine's schema (#383)
- **persistence**: Apply the documents schema when the host starts (#380)
- **persistence**: Migrate every database that has a schema (#378)
- **persistence**: Write one schema per database for every engine (#377)
- **persistence**: Add the documents engine's samples (#373)
- **persistence**: Serve pragmatic's entities on the documents engine (#371)
- **persistence**: Share the captured values of a lambda across engines (#370)
- **persistence**: Add the documents engine runtime and its suite (#366)
- **persistence**: Add the sql engine's bridge to pragmatic's contracts (#362)
- **persistence**: Mark a trait's child with the entity it belongs to (#360)
- **specification**: Make the composition nodes public (#358)
- **persistence**: Bind sql chains on the shape persistence emits (#357)
- **persistence**: Add the sql engine runtime and its suite (#348)
- **persistence**: Emit the entity's shape for every engine (#346)
- **persistence**: Carry the persistence engine to the host (#342)
- **persistence**: Let a boundary name its persistence engine (#340)
- **migrations**: Migrate mysql and oracle, and round-trip checks (#338)

### Bug Fixes

- **skills**: Refuse a version move while notes say it is unreleased (#816)
- **logging**: Write each entry to one console, on one line (#815)
- **actions**: Make a nullable dependency field optional for the invoker (#813)
- **authorization**: Act on the request's tenant over http (#811)
- **persistence**: Run the outbox phases on a save that writes nothing (#805)
- **actions**: Stage the nested operations' events for the outbox (#804)
- **notifications**: Resolve a user or a role through directories (#802)
- **events**: Send an operation's declared events through the outbox (#801)
- **endpoints**: Bind an exposed get action's optional init input (#782)
- **persistence**: Keep a tph derived type's string length in the schema (#774)
- **audit**: Record an entry's tenant and a correlation without tracing (#773)
- **composition**: Read an application host's cors origins from config (#771)
- **persistence**: Fill a computed default at the save, from the scope (#770)
- **events**: Run an inline handler in an operation of its own (#769)
- **actions**: Fill an action's event from its loaded row and result (#768)
- **persistence**: Reload a lookup's cache after a committed write (#764)
- **persistence**: Let a decimal declare its precision and scale (#762)
- **identity**: Let keycloak map no realm role (#760)
- **authorization**: Put roles assigned in a store among the caller's (#758)
- **sql**: Declare long columns MySQL and Oracle can create (#757)
- **persistence**: Run an entity's OnSaving hook at the save (#756)
- **persistence**: Write a string past 4000 characters whole on sql (#718)
- **actions**: Run a nested operation's invalidation after the commit (#715)
- **persistence**: Apply a default sort last on the sql and doc engines (#714)
- **sourcegen**: Declare a long column as max on the sql engine (#713)
- **jobs**: Declare the job store as provided by the host (#710)
- **i18n**: Map a localized string nobody declared in the model builder (#709)
- **persistence**: Join an open transaction with a savepoint on sql (#708)
- **actions**: Hold a nested action's events for the owner's commit (#706)
- **messaging**: Answer an outbox inspection the pump drains mid-read (#705)
- **notifications**: Route an address only to the channels it belongs to (#704)
- **testing**: Take the isolation test's tenants from the contract host (#702)
- **actions**: Validate the loaded entities an action changed (#701)
- **generator**: Order a default sort after the caller's (#697)
- **generator**: Call an endpoint processor through its interface (#695)
- **generator**: Write max for a sql server length over its limit (#694)
- **generator**: Detect sql server by the type its provider ships (#692)
- **persistence**: Read the tenant store in a scope during the preload (#691)
- **i18n**: Follow the application's fallback chain in localizedstring (#690)
- **identity**: Bind the current user from a referenced module (#689)
- **lifecycle**: Report a raised event on an entity that cannot raise it (#688)
- **composition**: Register the boundary of a module with only queries (#687)
- **jobs**: Say the host provides the recurring job registrar and store (#685)
- **patch**: Skip a member the patch does not declare on a partial reader (#683)
- **multitenancy**: Give every tenant refusal a problem body and a code (#682)
- **multitenancy**: Challenge a request with no credentials with 401 (#681)
- **actions**: Validate a void domain action's inputs (#680)
- **internationalization**: Follow cldr's plural rules for whole numbers (#679)
- **actions**: Check each row of a loaded list against its invariants (#678)
- **temporal**: Answer null for a cron expression that never fires (#677)
- **internationalization**: Save a localized string changed in place (#676)
- **validation**: Let the generated regex check pass an empty text (#673)
- **endpoints**: Refuse an enum value the enum does not define (#672)
- **persistence**: Join an open transaction with a savepoint on ef core (#671)
- **persistence**: Configure a many-to-many to a type the boundary reads (#669)
- **events**: Count a failing handler as the outbox entry's attempt (#668)
- **testing**: Name a transition contract after the entity it moves (#667)
- **persistence**: Erase a soft entity removed inside a suspended scope (#666)
- **notifications**: Send an overridden channel only to its own address (#664)
- **storage**: Read, check and delete a blob through the account's client (#662)
- **migrations**: Compare a postgresql default without its trailing cast (#661)
- **composition**: Map the remote dispatcher only where it is enabled (#660)
- **authorization**: List every generated permission, and keep its name (#658)
- **traits**: Create a trait child only on a parent the caller sees (#657)
- **authorization**: An assignment gives only what the assigner holds (#656)
- **persistence**: Give a documents entity's logic key its unique index (#609)
- **traits**: Read a trait child with its parent's visibility on ef core (#606)
- **authorization**: Declare the management package's column lengths (#600)
- **persistence**: Register each data scope rule under its untyped shape (#599)
- **persistence**: Read a to-one navigation past its owner and scopes (#596)
- **persistence**: Read a column's length from validation's maxlength (#589)
- **persistence**: Declare new the create a derived entity shares (#588)
- **messaging**: Seed a saga's compensation without reflection (#587)
- **persistence**: Hold one open stretch per parent in the sql schema (#586)
- **showcase**: Generate the json context on the engine projects (#584)
- **persistence**: Bind a set parameter as an array on postgresql (#583)
- **resource**: Declare the read's filter on the generated source (#579)
- **composition**: Register generated values on an engine-only host (#578)
- **persistence**: Name ef core's schema columns after [Column] (#577)
- **generator**: Fill the weak caches atomically (#576)
- **persistence**: Order a scaffolded search by the key column (#570)
- **persistence**: Order sql sorts by the member's column (#569)
- **persistence**: Apply format and converters in sql projections (#567)
- **persistence**: Generate values on the sql and documents engines (#565)
- **migrations**: Let a host without a sql driver turn migrations on (#560)
- **persistence**: Register the filter toggle with an engine boundary (#559)
- **audit**: Stop the management package from carrying ef core (#558)
- **composition**: Write ef core into a host only when it references it (#557)
- **messaging**: Close consumer subscriptions where they are bound (#556)
- **persistence**: Translate a constant condition on the documents engine (#544)
- **persistence**: Format and convert a documents projection's members (#543)
- **persistence**: Run an entity hierarchy on the sql engine (#541)
- **persistence**: Leave a projectable member out of an engine's grid (#522)
- **persistence**: Write a paged query's page and size on the engines (#513)
- **persistence**: Map a related field into a non-nullable string (#500)
- **persistence**: Read a required include without a null branch on sql (#499)
- **persistence**: Set a private value object through its accessor on sql (#483)
- **persistence**: Compile a scaffolded query on the persistence engines (#482)
- **resource**: Resolve a scaffolded mutation's persistence engine (#481)
- **endpoints**: Read an autocomplete through the engine's compiled read (#480)
- **aot**: Build the two-engine smoke with its boundaries' event outbox (#470)
- **persistence**: Translate a pragmatic entity's id on the docs engine (#462)
- **migrations**: Refuse an unregistered provider name among several (#454)
- **audit**: Create every index of the trail in the ado.net dialects (#453)
- **migrations**: Refuse a schema without a provider when several exist (#452)
- **audit**: Name the pruned-ranges table as ef core does in the dialects (#449)
- **persistence**: Describe a module's engine entities in its metadata (#447)
- **persistence**: Keep pragmatic entities out of a sql database schema (#446)
- **specification**: Keep the extensions' parameter names free of clashes (#445)
- **audit**: File [Audited] entries by the trail's registered naming (#444)
- **audit**: Migrate the trail's entries with all four of their indexes (#443)
- **migrations**: Take the resolved provider's migration lock (#442)
- **migrations**: Register the mysql and oracle drivers as the others (#436)
- **persistence**: Require a tenant on the engines where the app does (#435)
- **privacy**: Give the registry's blind index a type sql server indexes (#430)
- **persistence**: Give [Identity] keys identity columns in sql schemas (#422)
- **migrations**: Fit names to the database's identifier limit (#413)
- **persistence**: Keep the sql bulk writes to the caller's rules (#408)
- **persistence**: Compile the invokers' specifications on the engines (#388)
- **composition**: Name the schema the persistence generator wrote (#387)
- **persistence**: Connect the mongo driver without a wait handle (#382)
- **persistence**: Write a sql server schema that migrates (#374)
- **sourcegen**: Compare every field of the entity model (#344)
- **migrations**: Write the schema audit with a generated json context (#335)
- **persistence**: Read a grid filter range as a min or max bound (#332)
- **persistence**: Refuse a grid filter operator the property disallows (#331)
- **persistence**: Refuse a clause the grid bridge cannot apply (#329)
- **documents**: Bound the number of fields in a csv row (#327)
- **persistence**: Refuse a grid clause the adapter cannot apply (#326)
- **persistence**: Apply the primeng column filters that arrive as json (#323)
- **messaging**: Dead-letter a queued message whose headers do not parse (#322)
- **persistence**: Bound a grid filter's width, and fuzz the adapters (#319)
- **gate**: Run against the script's repository from any directory (#305)
- **build**: Pin the trimmer package so lock files stop following the sdk (#304)
- **benchmarks**: Let the ratchet allow what moves between runs (#300)
- **documents**: Remove the pdf render option that batched pages (#295) [**breaking**]

### Performance

- **benchmarks**: Stop the twitter string probe copying its output (#306)
- **serialization**: Write response strings inside runs (#297)
- **endpoints**: Probe the string path under the host's escaping (#296)
- **documents**: Lay a long pdf table out in bounded chunks (#293)

### Refactoring

- **messaging**: Move the sagas' ef core half to messaging.efcore (#548)
- **showcase**: Declare the two loads that include navigations (#469)
- **showcase**: Read through specifications where no include is due (#467)
- **audit**: Share the audited change and the chain's rules (#416)
- **messaging**: Share the outbox capture, claim and purge (#414)
- **messaging**: Move the ef core outbox capture to messaging.efcore (#411)
- **events**: Move the store-free outbox parts into pragmatic.events (#409)
- **persistence**: Split the documents engine into a core package (#376)
- **persistence**: Split the sql engine into a core package (#375)
- **persistence**: Move the documents generation into the generator (#368)
- **persistence**: Write the documents generator's files by template (#367)
- **persistence**: Share the engine bridges' decisions in one place (#364)
- **result**: Move the database rule errors into the core package (#359)
- **persistence**: Move the sql generation into the source generator (#356)
- **persistence**: Render the sql generator's code from templates (#354)

### Documentation

- Say what Native AOT covers now that the engines are measured (#817)
- **authorization**: Give the recipe for renaming a role (#810)
- **authorization**: Name the role provider in the skill and stores (#798)
- Record the later gaps an application on the packages found (#795)
- **persistence**: Say a grouping has no row for a value with no rows (#767)
- **notes**: Show the non-generic attribute and a string body (#721)
- **skills**: Read another boundary through its published contract (#720)
- **skills**: Register authorization and tenancy in the scaffold host (#719)
- **documents**: Name the pdf platforms and the linux font requirement (#665)
- **persistence**: Add a guide to the sql and documents engines (#434)
- **skills**: Point the skills at the 1.0.0-alpha.3 packages (#292)

### Testing

- **caching**: Read only the test's own activities in observability (#716)
- **persistence**: Take the as-of instant from the database's clock (#703)
- **showcase**: Run the integration suite on the documents engine host (#610)
- **showcase**: Run the integration suite on the sql engine host (#608)
- **persistence**: Start the sql suite's servers one by one, pin mssql (#493)
- Time a refused mongo start from the container's start (#466)
- **persistence**: Fail a mongodb start at once when the server exits (#457)
- **persistence**: Fail the sql suite when its containers do not start (#455)
- **documents**: Tell a pdf leak from allocator steps by the median (#450)
- **result**: Serialize the classes that reset the error registry (#386)
- **showcase**: Fix the dates the time zone test writes (#379)
- **persistence**: Run two boundaries on two engines in one host (#372)
- **persistence**: Check the documents generation in the unified suite (#369)
- **fuzz**: Give the json harnesses a libfuzzer dictionary (#324)
- **temporal**: Fuzz the json converters and the temporal parsers (#320)
- **documents**: Fuzz the csv reader, and state what it accepts (#316)
- **documents**: Fuzz the xlsx reader, and refuse a sheet it cannot find (#314)
- **agent**: Fuzz the frame codec, and set up fuzzing for the parsers (#313)

### Build System

- Move to the 10.0.404 sdk, past the brotli advisory (#823)
- **deps**: Bump the actions group across 1 directory with 5 updates (#573)
- Raise the generators to roslyn 4.14 (#350)

### CI/CD

- Build the osx-arm64 native libraries on macos-15 (#826)
- Skip the suites for the site and for packed markdown (#824)
- Build the sql server full-text image in a step of its own (#699)
- **benchmarks**: Give benchmarkdotnet's build fifteen minutes (#585)
- **gate**: Print where a source generator threw (#575)
- Run the container suites on ubuntu-latest with mongo 9 (#463)
- Restore the native libraries from the cache before fetching them (#425)
- Pin the container shards to 22.04, lift mysqlconnector to 2.6.1 (#407)
- **fuzz**: Fuzz each harness in its own nightly job (#333)
- Say why dependabot auto-merge needs a maintainer under the queue (#291)

### Chores

- **site**: Raise astro past the advisories on astro and undici (#814)

## [1.0.0-alpha.3] - 2026-10-16

### Features

- **showcase**: Seed demo hotels into the demo tenant on startup (#272)
- **documents**: Read typed template data through generated accessors (#257)

### Bug Fixes

- **logging**: Open a new json file after the old one rolls (#289)
- **documents**: Give a pdf render's native memory back when it returns (#276)
- **documents**: Read a worksheet whose relationship target is absolute (#273)
- **notifications**: Let the webhook sample's sink bind its own port (#271)
- **warehouse**: Make a hold that meets another writer again (#268)
- **result**: Name error extensions by the body naming rule (#250) [**breaking**]
- **deps**: Pin System.Security.Cryptography.Pkcs to 9.0.21 (#248)
- **openapi**: Let the host say whether its contract needs a caller (#245)
- **site**: Refuse a relative link to a file the repository lacks (#242)
- **identity**: Hash at the configured password work factor (#237)
- **openapi**: Serve the scalar reference without a tenant (#232)
- **i18n**: Answer a regional culture from its language's translation (#228)

### Performance

- **logging**: Write a classic call's json line through a kept writer (#287)
- **configuration**: Add a benchmark suite for tenant options reads (#277)
- **logging**: Keep an immutable array of context properties uncopied (#278)
- **endpoints**: Measure where re:dox's string lead on twitter.json is (#281)
- **documents**: Measure and state the peak memory of a render (#280)
- **documents**: Stop reallocating per row when a template reads data (#274)
- **persistence**: Detect changes once per save across interceptors (#267)
- **persistence**: Measure a grid search against a constant filter (#270)
- **persistence**: Add a benchmark suite for savechanges (#264)
- **documents**: Add a benchmark suite for templates, pdf and xlsx (#260)
- **documents**: Remove the task.run wrappers of renderers and readers (#254) [**breaking**]
- **logging**: Make a pushed context a node of the scopes' chain (#253)
- **logging**: Push request properties together in docs and benchmarks (#252)
- **serialization**: Format doubles with a port of ryu, same bytes (#251)
- **benchmarks**: Write every response competitor into a kept buffer (#249)
- **logging**: Keep a call site below its level to the level check (#238)

### Documentation

- **logging**: State the comparison as it stands after #134 (#285)
- **security**: List gossip datagrams as untrusted input (#282)
- **skills**: Answer the four gaps of the second consumer trial (#244)
- **testing**: Say what the docs tier runs and when ci picks it (#241)
- **security**: List the parsers that read untrusted input (#234)
- **showcase**: Start the showcase on postgresql as it runs (#231)
- **skills**: Scaffold generated tests and translations by default (#225)
- **site**: Say the agent page's packages come from nuget.org (#222)

### Testing

- **logging**: Measure steady-state allocations as the fewest of five (#290)
- **time-off**: Build the host once per what a test class changes (#236)

### Build System

- Build the native libraries in ci instead of committing them (#283)
- Keep the aot smokes from rewriting the referenced lock files (#269)
- **deps**: Bump the site group in /site with 2 updates (#262)
- **deps**: Bump the actions group with 7 updates (#263)
- Let a clone build with any newer .net 10 sdk (#255)

### CI/CD

- **benchmarks**: Judge every listed class and read referenced modules (#246)
- Run only the source checks for a markdown-only change (#240)
- **benchmarks**: Give the blocking concurrent scope row its own tolerance (#233)
- Select a benchmark class whose benchmarks are inherited (#216)

### Chores

- **skills**: Point the skills at the 1.0.0-alpha.2 packages (#221)

## [1.0.0-alpha.2] - 2026-10-12

### Features

- **scripts**: Move the skills to a new package version in one command (#219)
- **serialization**: Write a member typed object through the serializer (#153)
- **endpoints**: Write json responses through generated utf-8 writers (#126)
- **logging**: Write logged types through generated utf-8 writers (#121)
- **examples**: Log through pragmatic call sites in the reference apps (#115)
- **logging**: Pragmatic log call sites with a utf-8 state (#108)

### Bug Fixes

- **generator**: Name linq where generated code calls it (#204)
- **endpoints**: Read a body's json metadata outside the 415 catch (#203)
- **actions**: Cache a permission requirement per host registry (#201)
- **configuration**: Bind generated options without optionsbuilder.bind (#198)
- **configuration**: Infer a section only by stripping options (#196)
- **contracts**: Read the manifest's wire name in mcp and the ts clients (#185)
- **client**: Keep endpoints with no response type in the ts client (#184)
- **logging**: Keep a redactor the provider factory set (#182)
- **contracts**: Name acronym-led properties as the server writes them (#181)
- **logging**: Derive an unset event id as microsoft's generator does (#169) [**breaking**]
- **logging**: Keep a text entry on one line whatever its values hold (#167)
- **tests**: Stop depending on the checkout's line endings (#163)
- **samples**: Keep the agent and gateway samples out of quarantine (#162)
- **serialization**: Write a type through the context as reflection does (#147)
- **gate**: Keep the output tail when a failure has no test name (#120)
- **logging**: Match short sensitive terms as words of a property name (#119)
- **logging**: Mask a property redacted by name in the message as well (#117)
- **site**: Resolve postcss-selector-parser to the patched 7.1.6 (#110)
- **logging**: Attach the redactor and json seam to custom providers (#102)
- **logging**: Make logging and declared redaction aot-safe (#100)
- **logging**: Let the lower priority value win between context providers (#98)
- **logging**: Include no context property when the filter mode is none (#97)
- **logging**: Read thread and request context on every call (#96)
- **logging**: Write scopes as a json object in the json provider (#94)
- **logging**: Write the level in bootstrap log lines (#89)
- **logging**: Leave the command line out of process context (#88)
- **redaction**: Render a redacted entry the way the framework does (#87)
- **logging**: Route the bootstrap logger through the provider's logger (#86)
- **logging**: Write log files and streams without a byte order mark (#84)
- **logging**: Keep declared members out of the rendered message (#79)
- **logging**: Make the library comparison measure the same work (#78)
- **messaging**: Give the generated pipeline and saga log methods a body (#76)
- **native**: Drop core2, and record the advisories nothing can fix (#48)
- **native**: Stop a nested PDF from overflowing the host's stack (#40)

### Performance

- **email**: Hash the dkim body as it is canonicalized (#209)
- **imaging**: Read and write image streams without managed copies (#208)
- **storage**: Stream gcs, sftp and ftp downloads instead of buffering (#207)
- **logging**: Bound the enhanced json provider's queue (#206)
- **agent**: Serialize the wire protocol through generated json (#205)
- **configuration**: Bind tenant options through a generated binder (#193)
- **persistence**: Pass grid and hierarchy filter values as parameters (#192)
- **authorization**: Resolve data scopes on the caller's thread, once (#190)
- **logging**: Build a pushed context's properties in one array (#188)
- **caching**: Log the cache stack through generated call sites (#177)
- **persistence**: Log ef core through generated call sites (#176)
- **messaging**: Log through generated call sites (#171)
- **actions**: Log through generated call sites (#170)
- **result**: Measure every operation against the code it replaces (#160)
- **serialization**: Write what the encoder cannot change in one run (#148)
- **logging**: Write a classic call from its state, not from an entry (#135) [**breaking**]
- **logging**: Write a call site's json line as bytes when it can (#133)
- **logging**: Take a third off a call site's json line (#127)
- **endpoints**: Measure what writing a response body costs (#104)
- **logging**: Cut the per-call cost of context enrichment (#93)

### Documentation

- **skills**: Say how to keep skill descriptions with many plugins (#220)
- **security**: Say where the committed native libraries come from (#217)
- **logging**: Commit the probe report the one-array change measured (#191)
- **skills**: Keep every skill file under the 500-line recommendation (#187)
- **skills**: Describe the whole plugin and the feed as it is now (#186)
- **contributing**: Say how an issue is taken and when it is free (#164)
- **showcase**: Let the generator add the id of the confirm mutation (#161)
- Write the package descriptions without em dashes (#75)
- Write the package readmes without em dashes (#74)
- Write the diagnostics index headings without an em dash (#73)
- Write the rest of the use skills without em dashes (#72)
- Write the first half of the use skills without em dashes (#71)
- Write the skill references without em dashes (#70)
- Write the persistence guides without em dashes (#69)
- Write the abstractions guides without em dashes (#68)
- Write the generator contributor guides without em dashes (#67)
- Write the temporal guides without em dashes (#66)
- Write the documents guides without em dashes (#65)
- Write the messaging guides without em dashes (#64)
- Write the actions and endpoints guides without em dashes (#63)
- Write three more module guides without em dashes (#62)
- Give the docs site a preview image, and the roadmap the feed (#60)
- **email**: Say that SMTP refuses a connection TLS cannot secure (#58)
- Write three more module guides without em dashes (#50)
- Write four more module guides without em dashes (#49)
- **security**: Describe the supply chain and the choices behind it (#47)
- Write six more module guides without em dashes (#41)
- Write five more module guides without em dashes (#38)
- Write the site and repo docs without em dashes (#36)
- Write ten module guides without em dashes (#37)
- **agents**: The gate for a change, the copies, how to test an effect (#34)
- Install from nuget.org, the local feed only for unreleased builds (#32)

### Testing

- **logging**: Run the trace-listener test classes in one collection (#212)
- **logging**: Measure the generated call site against microsoft's (#112)
- **result**: Make the result benchmarks measure the work (#111)
- **warehouse**: Say what failed when the drain test sees a 5xx (#103)
- **configuration**: Wait for the watcher to subscribe, not for a delay (#44)

### Build System

- Lock every restore to a committed packages.lock.json (#168)
- **deps**: Bump astro from 7.3.5 to 7.3.6 in /site in the site group (#151)
- Restore every package of the repository from nuget.org alone (#46)
- **site**: Move the docs site to sharp 0.35 (#45)
- **site**: Move to astro 7, starlight 0.42 and typescript 7 (#35)
- **deps**: Bump the site group across 1 directory with 4 updates (#23)
- Link a package readme to the repository, not to its own files (#31)

### CI/CD

- Stop and name a test that makes no progress (#213)
- Take codeql and the duplicate samples off the pull-request path (#200)
- **benchmarks**: Run only the benchmarks a pull request changes (#174)
- Run the container suites in three shards beside the gate (#165)
- Run the benchmarks with an allocation ratchet and same-job a/b (#105)
- Attest the packages as nuget.org serves them (#61)
- Give every workflow a read-only token by default (#39)
- **release**: Attach the provenance bundle to the GitHub Release (#43)
- Rate the supply chain with openssf scorecard (#33)

### Chores

- **showcase**: Format the agent demo's responses without a pipe (#42)

## [1.0.0-alpha.1] - 2026-10-03

### Features

- Initial public release

### Bug Fixes

- **messaging**: Retry a failed connect instead of stopping the host (#30)
- **messaging**: Report a request the transport failed to send unanswered (#29)
- **messaging**: Mark a rabbitmq exchange declared once the broker has it (#26)
- **examples**: Tag warehouse availability per product
- **messaging**: Bind channel subscriptions before the host starts

### Documentation

- Changelog for 1.0.0-alpha.1
- Compile-time metaprogramming, in plain punctuation
- One status section per module, in the roadmap's words
- Send questions to discussions, with a support page
- **readme**: Link the site up top, say what new-app asks
- **readme**: Point the agent tip at the skills repository

### Testing

- **examples**: Carry the host's errors on the warehouse 503 assertion (#27)
- **messaging**: Hold the sql connect instead of racing it
- **jobs**: Run barrier contenders on their own threads

### Build System

- **deps**: Patch-only updates for the site's 0.x packages
- **deps**: Propose only minor and patch updates for the site

### CI/CD

- **release**: Check out global.json before setting up the sdk (#25)
- Keep the gate's failure record when a run is red (#24)
- **release**: Attest the packages and attach the sbom
- Pin every action to a commit and move off node 20
- **codeql**: Grant the analysis read access to actions

<!-- generated by git-cliff -->
