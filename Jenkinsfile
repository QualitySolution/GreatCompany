/*
 * Что делает пайплайн:
 * - Собирает Windows setup (NSIS) на узле Win и сохраняет его как артефакт.
 * - При включённом Publish выкладывает setup на сервер files.qsolution.ru.
 * - На каждом запуске из main публикует документацию на doc.great.qs-it.ru.
 */
properties([parameters([
	booleanParam(defaultValue: false, description: 'Выкладывать WinSetup на сервер files.qsolution.ru', name: 'Publish'),
])])

def jobs = [:]

jobs['Windows Build'] = {
	node('Win') {
		stage('Git Win') {
			checkout([
				$class: 'GitSCM',
				branches: scm.branches,
				doGenerateSubmoduleConfigurations: scm.doGenerateSubmoduleConfigurations,
				extensions: scm.extensions + [submodule(recursiveSubmodules: true)],
				userRemoteConfigs: scm.userRemoteConfigs
			])
		}
		stage('Test') {
			powershell 'Remove-Item -Path "GreatCompany.Test\\TestResults" -Force -Recurse -ErrorAction SilentlyContinue'
			try {
				bat 'dotnet test GreatCompany.Test\\GreatCompany.Test.csproj --configuration Release --logger trx'
			} finally {
				mstest testResultsFile: 'GreatCompany.Test/TestResults/*.trx', keepLongStdio: true
			}
		}
		stage('Build App') {
			bat 'dotnet publish GreatCompany\\GreatCompany.csproj --configuration Release -r win-x64 --no-self-contained'
		}
		stage('Win Setup') {
			powershell 'Remove-Item -Path "WinInstall\\Files" -Force -Recurse -ErrorAction SilentlyContinue'
			powershell 'Remove-Item -Path "WinInstall\\GreatCompany-*.exe" -Force -ErrorAction SilentlyContinue'
			powershell 'New-Item -Path "WinInstall\\Files" -ItemType Directory'
			powershell 'Copy-Item -Path "GreatCompany\\bin\\Release\\net10.0\\win-x64\\publish\\*" -Destination "WinInstall\\Files" -Recurse -Force'
			powershell '''
				chcp 65001
				& cd "WinInstall"
				& "C:\\Program Files (x86)\\NSIS\\makensis.exe" /INPUTCHARSET UTF8 "GreatCompany.nsi"
			'''
			archiveArtifacts artifacts: 'WinInstall\\GreatCompany-*.exe', onlyIfSuccessful: true
		}
		if (params.Publish) {
			stage('Publish') {
				bat 'scp WinInstall\\GreatCompany-*.exe root@odysseus.srv.qsolution.ru:/var/www/files/GreatCompany/'
			}
		}
	}
}

if (env.BRANCH_NAME == 'main') {
	jobs['Documentation'] = {
		node('Linux') {
			stage('Git Docs') {
				checkout scm
			}
			stage('Build Docs') {
				dir('docs') {
					sh 'npm ci && npm exec -- antora generate --clean --stacktrace antora-playbook.yml'
				}
			}
			stage('Publish Docs') {
				sh 'rsync -viza --checksum --delete docs/build/site/ root@odysseus.srv.qsolution.ru:/var/www/doc-greatcompany/'
			}
		}
	}
}

parallel jobs
